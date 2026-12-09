using System.Collections.Generic;
using SubGame.Core;
using Unity.Netcode;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// A struck magnesium flare lying where a diver tossed it (milestone 4, GameplayLoop §9: it holds the Congregation and
    /// marks rooms and routes). It burns red for a minute: while it gives any light, no figure that light reaches can move
    /// (<see cref="CongregationFigure.LitByAnyone"/>), out to its light's own range, as the lamp's rule reads the lamp
    /// (pass 1, R1-4). Spent, the blackened stick stays where it fell until the boat is home, when the sea is cleared
    /// (<see cref="GameSession.ServerClearSea"/>).
    ///
    /// The server spawns it where it lands and says when it was lit; every peer works out how bright it burns from the
    /// server's clock, and draws the toss from the diver's hand.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public sealed class Flare : NetworkBehaviour
    {
        public static readonly List<Flare> All = new List<Flare>();

        [SerializeField] private Transform body;
        [SerializeField] private Light glow;
        [SerializeField] private Renderer tip;
        [SerializeField] private ParticleSystem bubbles;
        [SerializeField] private AudioSource burn;
        [SerializeField] private float glowIntensity = 18f;
        [SerializeField] private float tipEmission = 9f;
        [SerializeField] private float tossSeconds = 0.45f;

        private readonly NetworkVariable<double> litAt = new NetworkVariable<double>(-1.0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private readonly NetworkVariable<Vector3> tossedFrom = new NetworkVariable<Vector3>(Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private MaterialPropertyBlock block;
        private Color tipColor = new Color(1f, 0.16f, 0.07f);
        private float tossT = 1f;
        private bool spent;
        private float burnSeconds = 60f;
        private float seed;

        public void Configure(Transform newBody, Light newGlow, Renderer newTip, ParticleSystem newBubbles, AudioSource newBurn)
        {
            body = newBody;
            glow = newGlow;
            tip = newTip;
            bubbles = newBubbles;
            burn = newBurn;
        }

        /// <summary>Seconds since it was struck, on the server's clock; negative before.</summary>
        public float Age
        {
            get
            {
                if (litAt.Value < 0.0 || NetworkManager == null) return -1f;
                return (float)(NetworkManager.ServerTime.Time - litAt.Value);
            }
        }

        /// <summary>Giving light, so holding every figure that light reaches.</summary>
        public bool Holds => litAt.Value >= 0.0 && FlareModel.Holds(Age, burnSeconds);

        /// <summary>How far its light reaches, and so how far it holds (pass 1, R1-4: it held 6 m where its light reached 8).</summary>
        public float HoldRadius => glow != null ? glow.range : 8f;

        public bool Burning => litAt.Value >= 0.0 && Age < burnSeconds;

        /// <summary>Where its light comes from: the burning end.</summary>
        public Vector3 LightPosition => glow != null ? glow.transform.position : transform.position + Vector3.up * 0.1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => All.Clear();

        private Vector3 pendingHand;
        private double pendingLitAt = -1.0;

        /// <summary>Server, before it spawns: lit at <paramref name="serverTime"/>, tossed from the diver's hand. The server's
        /// spawn writes them (OnNetworkSpawn runs before the spawn goes out), so the spawn itself carries them and a
        /// crewmate's machine sees the toss and hears the strike. (Set after the spawn they arrived a tick later and the
        /// flare just appeared, lit; set before it, Netcode warned of a variable written outside a spawned object.)</summary>
        public void PrepareLit(Vector3 hand, double serverTime)
        {
            pendingHand = hand;
            pendingLitAt = serverTime;
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer && pendingLitAt >= 0.0)
            {
                tossedFrom.Value = pendingHand;
                litAt.Value = pendingLitAt;
            }

            All.Add(this);
            GameConfig config = GameSession.ActiveConfig;
            if (config != null) burnSeconds = config.FlareBurnSeconds;
            block = new MaterialPropertyBlock();
            seed = (transform.position.x * 3.1f + transform.position.z * 1.7f) % 100f;
            // Just struck: tossed and heard. A crewmate's machine sees it with the spawn a few hundredths of a second "before"
            // it was lit, by its estimate of the server's clock (the coop bots measured -0.04 s), so a small negative age is
            // a new flare too. One already lying there when this peer joined isn't tossed again.
            bool lit = litAt.Value >= 0.0;
            float age = Age;
            tossT = lit && age < tossSeconds ? 0f : 1f;
            if (lit && age < 1f) AudioDirector.PlayOneShot(SfxId.FlareStrike, transform.position);
            Refresh();
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            if (burn != null) burn.Stop();
        }

        private void Update()
        {
            if (!IsSpawned) return;
            if (tossT < 1f && body != null)
            {
                // The toss: a short lob from the hand to where it lies, landing with the lit end down the line of the throw.
                tossT = Mathf.Min(1f, tossT + Time.deltaTime / tossSeconds);
                Vector3 from = tossedFrom.Value;
                Vector3 to = transform.position;
                Vector3 p = Vector3.Lerp(from, to, tossT) + Vector3.up * (Mathf.Sin(tossT * Mathf.PI) * 0.35f);
                body.position = p;
                body.rotation = transform.rotation * Quaternion.Euler(-360f * (1f - tossT), 0f, 0f);
                if (tossT >= 1f) body.SetPositionAndRotation(transform.position, transform.rotation);
            }

            Refresh();
        }

        private void Refresh()
        {
            float age = Age;
            float b = age >= 0f ? FlareModel.Brightness(age, burnSeconds) : 0f;
            // The magnesium's flutter: two noises, never a regular pulse.
            float flutter = 0.82f + 0.12f * Mathf.PerlinNoise(Time.time * 11f, seed) + 0.06f * Mathf.PerlinNoise(Time.time * 37f, 0.7f);
            float level = b * flutter;
            bool lit = level > 0.002f;
            if (glow != null)
            {
                if (glow.enabled != lit) glow.enabled = lit;
                if (lit) glow.intensity = glowIntensity * level;
            }

            if (tip != null && block != null)
            {
                tip.GetPropertyBlock(block);
                // Spent, the end is charred black; burning, it glows white-hot through the red.
                Color c = lit ? Color.Lerp(tipColor, Color.white, 0.35f * level) * (tipEmission * level) : Color.black;
                block.SetColor(EmissionColor, c);
                tip.SetPropertyBlock(block);
            }

            bool burning = lit && age >= 0f && age < burnSeconds;
            if (age >= burnSeconds && tossT >= 1f)
            {
                // Burnt out: nothing about it changes again until the sea is cleared (pass 1, R1-9: it refreshed every frame).
                if (glow != null) glow.enabled = false;
                if (bubbles != null && bubbles.isPlaying) bubbles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                if (burn != null && burn.isPlaying) burn.Stop();
                spent = true;
                enabled = false;
                return;
            }

            if (bubbles != null)
            {
                if (burning && !bubbles.isPlaying) bubbles.Play();
                else if (!burning && bubbles.isPlaying) bubbles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }

            if (burn != null)
            {
                if (burning)
                {
                    if (!burn.isPlaying) burn.Play();
                    burn.volume = Mathf.Clamp01(b);
                }
                else if (burn.isPlaying)
                {
                    burn.Stop();
                }
            }

            spent = age >= burnSeconds;
        }

        /// <summary>Burnt out: a black stick on the floor.</summary>
        public bool Spent => spent;

        /// <summary>Drawn in the air between the hand and where it lands (its first moments on this peer).</summary>
        public bool Tossing => tossT < 1f;
    }
}

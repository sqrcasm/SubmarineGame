using SubGame.Core;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// What a diver carries, held in front of the chest (playtest AN-007): the last piece of scrap picked up is shown in
    /// the Carry pose with both hands on its sides (DiverIK), on every peer. Visual only: the items live in PlayerInventory.
    /// Hidden while seated, swimming or dead (the scrap is still carried).
    /// </summary>
    [DefaultExecutionOrder(100)]   // after DiverAnimator's lean, so the piece rides the final chest
    public sealed class CarryVisual : MonoBehaviour
    {
        private const float MaxSize = 0.42f;      // longest side of the carried piece, metres
        private const float MaxHeavy = 0.7f;      // a two-handed piece shows at (nearly) its own size (milestone 2)
        private const float Ahead = 0.36f;        // in front of the chest bone
        private const float Below = 0.2f;         // below it

        private PlayerInventory inventory;
        private DiverController controller;
        private Animator animator;
        private Transform holder;
        private GameObject visual;
        private float halfWidth;
        private int shownItem = int.MinValue;
        private int shownCount = -1;

        /// <summary>True while a carried piece is shown in the hands (drives the Carry pose and the hand IK).</summary>
        public bool Carrying { get; private set; }

        /// <summary>Where the hands go on the carried piece (world space), valid while Carrying.</summary>
        public Vector3 LeftGrip => holder != null ? holder.TransformPoint(new Vector3(-(halfWidth + 0.015f), 0f, 0f)) : Vector3.zero;
        public Vector3 RightGrip => holder != null ? holder.TransformPoint(new Vector3(halfWidth + 0.015f, 0f, 0f)) : Vector3.zero;

        private void Awake()
        {
            inventory = GetComponent<PlayerInventory>();
            controller = GetComponent<DiverController>();
            animator = GetComponentInChildren<Animator>(true);
            holder = new GameObject("CarriedItem").transform;
            holder.SetParent(transform, false);
        }

        private void LateUpdate()
        {
            int count = inventory != null && inventory.IsSpawned ? inventory.Count : 0;
            int item = count > 0 ? inventory[count - 1].ItemIndex : -1;
            if (item != shownItem || count != shownCount) Show(item, count);
            byte flags = controller != null && controller.Animation != null ? controller.Animation.Flags : (byte)0;
            bool hidden = (flags & (DiverController.FlagSeated | DiverController.FlagSwimming | DiverController.FlagDead)) != 0;
            bool on = visual != null && !hidden;
            if (visual != null && visual.activeSelf != on) visual.SetActive(on);
            Carrying = on;
            if (!on || animator == null) return;

            // Ride with the chest (so breathing and the walk sway move it), facing the way the body faces.
            Transform chest = animator.GetBoneTransform(HumanBodyBones.UpperChest);
            if (chest == null) chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            Transform body = animator.transform;
            if (chest == null) return;
            holder.SetPositionAndRotation(chest.position + body.forward * Ahead - body.up * Below, body.rotation);
        }

        private void Show(int itemIndex, int count)
        {
            shownItem = itemIndex;
            shownCount = count;
            if (visual != null) Destroy(visual);
            visual = null;
            GameConfig config = GameSession.ActiveConfig;
            if (itemIndex < 0 || config == null || itemIndex >= config.Items.Count) return;
            GameObject prefab = config.Items[itemIndex].WorldPrefab;
            if (prefab == null) return;

            // A render-only copy of the pickup: its meshes and materials, none of its network or physics parts.
            visual = new GameObject("Carried_" + config.Items[itemIndex].Id);
            visual.transform.SetParent(holder, false);
            var bounds = new Bounds();
            bool any = false;
            foreach (MeshFilter mf in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                var mr = mf.GetComponent<MeshRenderer>();
                if (mf.sharedMesh == null || mr == null) continue;
                var part = new GameObject(mf.name);
                part.transform.SetParent(visual.transform, false);
                Matrix4x4 m = prefab.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                part.transform.localPosition = m.GetColumn(3);
                part.transform.localRotation = m.rotation;
                part.transform.localScale = m.lossyScale;
                part.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var r = part.AddComponent<MeshRenderer>();
                r.sharedMaterials = mr.sharedMaterials;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                Bounds b = TransformBounds(m, mf.sharedMesh.bounds);
                if (any) bounds.Encapsulate(b);
                else bounds = b;
                any = true;
            }

            if (!any)
            {
                Destroy(visual);
                visual = null;
                return;
            }

            // Centre the piece on the holder and keep it a size two hands can hold.
            float max = config.Items[itemIndex].TwoHanded ? MaxHeavy : MaxSize;
            float scale = Mathf.Min(1f, max / Mathf.Max(0.01f, Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z))));
            visual.transform.localScale = Vector3.one * scale;
            visual.transform.localPosition = -bounds.center * scale;
            halfWidth = bounds.extents.x * scale;
            foreach (Transform t in visual.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = gameObject.layer;
        }

        private static Bounds TransformBounds(Matrix4x4 m, Bounds b)
        {
            Vector3 c = m.MultiplyPoint3x4(b.center);
            Vector3 e = b.extents;
            Vector3 ax = m.MultiplyVector(new Vector3(e.x, 0f, 0f)), ay = m.MultiplyVector(new Vector3(0f, e.y, 0f)), az = m.MultiplyVector(new Vector3(0f, 0f, e.z));
            var ext = new Vector3(Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x), Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y), Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z));
            return new Bounds(c, ext * 2f);
        }
    }
}

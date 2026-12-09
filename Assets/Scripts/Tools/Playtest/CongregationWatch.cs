#if UNITY_EDITOR || DEVELOPMENT_BUILD
using SubGame.Core;
using UnityEngine;

namespace SubGame.Playtest
{
    /// <summary>
    /// The playtests' own light test for the Congregation, written apart from the game's (CongregationFigure.LitByAnyone):
    /// every diver's lamp as this machine draws it, by the lamp's own light, and every burning flare's light, with nothing in
    /// between. It reads only the lamps as drawn, a hair inside their cone and reach, so a figure it finds lit is one the game
    /// must hold on this machine too (the game also tests each crewmate's raw look). The solo watcher (PlaytestBot.
    /// WatchHeldFigures) and the co-op client (CoopClient) both use it (milestone 4, pass 2, R2-16).
    /// </summary>
    public static class CongregationWatch
    {
        private const float EdgeDegrees = 0.05f;
        private const float EdgeMetres = 0.01f;

        public static bool LitAsDrawn(Vector3 at, Vector3 forward, FigurePose pose)
        {
            int n = CongregationRules.SampleCount(pose);
            foreach (DiverController d in DiverController.All)
            {
                if (d == null || !d.LampLit) continue;
                d.LampRayDrawn(out Vector3 o, out Vector3 axis);
                d.LampReach(out float range, out float half);
                for (int i = 0; i < n; i++)
                {
                    Vector3 s = CongregationRules.SamplePoint(pose, i, at, forward);
                    if (Vector3.Distance(o, s) <= range - EdgeMetres && Vector3.Angle(axis, s - o) <= half - EdgeDegrees &&
                        !Physics.Linecast(o, s, GameLayers.WorldStaticMask, QueryTriggerInteraction.Ignore)) return true;
                }
            }

            foreach (Flare flare in Flare.All)
            {
                if (flare == null || !flare.Holds) continue;
                for (int i = 0; i < n; i++)
                {
                    Vector3 s = CongregationRules.SamplePoint(pose, i, at, forward);
                    if (Vector3.Distance(flare.LightPosition, s) <= flare.HoldRadius - EdgeMetres &&
                        !Physics.Linecast(flare.LightPosition, s, GameLayers.WorldStaticMask, QueryTriggerInteraction.Ignore)) return true;
                }
            }

            return false;
        }
    }
}
#endif

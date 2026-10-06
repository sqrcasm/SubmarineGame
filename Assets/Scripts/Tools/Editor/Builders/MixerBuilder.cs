using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Builds Assets/Audio/SubGameMixer.mixer: Master > Sfx, UI, Ambience, Exterior, with a Lowpass Simple on every
    /// group except UI and three snapshots. Interior (aboard / station halls: outside sounds muffled through the hull),
    /// Exterior (open air: everything clear) and Underwater (diver in the water: own sounds muffled, the sea louder).
    /// Unity has no public API for authoring mixers, so this drives the editor's internal controller via reflection.
    /// </summary>
    public static class MixerBuilder
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private struct Mix
        {
            public float SfxDb, SfxHz, AmbDb, AmbHz, ExtDb, ExtHz;
        }

        private static readonly Mix Interior = new Mix { SfxDb = 0f, SfxHz = 22000f, AmbDb = -2f, AmbHz = 1600f, ExtDb = -6f, ExtHz = 900f };
        private static readonly Mix Exterior = new Mix { SfxDb = 0f, SfxHz = 22000f, AmbDb = 0f, AmbHz = 22000f, ExtDb = 0f, ExtHz = 22000f };
        private static readonly Mix Underwater = new Mix { SfxDb = -2f, SfxHz = 1400f, AmbDb = 2f, AmbHz = 3200f, ExtDb = 0f, ExtHz = 2600f };

        public static AudioMixer Build()
        {
            if (AssetDatabase.LoadAssetAtPath<Object>(AudioAssets.MixerPath) != null) AssetDatabase.DeleteAsset(AudioAssets.MixerPath);
            BuildUtil.EnsureFolder("Assets/Audio");
            Assembly editor = typeof(Editor).Assembly;
            Type ctrlT = editor.GetType("UnityEditor.Audio.AudioMixerController");
            Type effT = editor.GetType("UnityEditor.Audio.AudioMixerEffectController");

            object controller = ctrlT.GetMethod("CreateMixerControllerAtPath", Any).Invoke(null, new object[] { AudioAssets.MixerPath });
            object master = ctrlT.GetProperty("masterGroup", Any).GetValue(controller);

            object Group(string name)
            {
                object g = ctrlT.GetMethod("CreateNewGroup", Any).Invoke(controller, new object[] { name, false });
                ctrlT.GetMethod("AddChildToParent", Any).Invoke(controller, new[] { g, master });
                return g;
            }

            object Lowpass(object group)
            {
                object e = Activator.CreateInstance(effT, "Lowpass Simple");
                effT.GetMethod("PreallocateGUIDs", Any).Invoke(e, null);
                ctrlT.GetMethod("AddNewSubAsset", Any).Invoke(controller, new[] { e, (object)false });
                group.GetType().GetMethod("InsertEffect", Any).Invoke(group, new[] { e, (object)1 });
                return e;
            }

            object sfx = Group("Sfx");
            object ui = Group("UI");
            object amb = Group("Ambience");
            object ext = Group("Exterior");
            object sfxLp = Lowpass(sfx);
            object ambLp = Lowpass(amb);
            object extLp = Lowpass(ext);

            // Snapshots: rename the default to Interior, clone two more.
            var snapshots = (Array)ctrlT.GetProperty("snapshots", Any).GetValue(controller);
            object interior = snapshots.GetValue(0);
            ((Object)interior).name = "Interior";
            MethodInfo clone = ctrlT.GetMethod("CloneNewSnapshotFromTarget", Any);
            clone.Invoke(controller, new object[] { false });
            clone.Invoke(controller, new object[] { false });
            snapshots = (Array)ctrlT.GetProperty("snapshots", Any).GetValue(controller);
            object exterior = snapshots.GetValue(1);
            object underwater = snapshots.GetValue(2);
            ((Object)exterior).name = "Exterior";
            ((Object)underwater).name = "Underwater";

            void Apply(object snap, Mix m)
            {
                SetVolume(controller, sfx, snap, m.SfxDb);
                SetVolume(controller, amb, snap, m.AmbDb);
                SetVolume(controller, ext, snap, m.ExtDb);
                SetVolume(controller, ui, snap, 0f);
                SetCutoff(controller, sfxLp, snap, m.SfxHz);
                SetCutoff(controller, ambLp, snap, m.AmbHz);
                SetCutoff(controller, extLp, snap, m.ExtHz);
            }

            Apply(interior, Interior);
            Apply(exterior, Exterior);
            Apply(underwater, Underwater);
            ctrlT.GetProperty("startSnapshot", Any).SetValue(controller, interior);
            ctrlT.GetProperty("TargetSnapshot", Any).SetValue(controller, interior);

            // Editor-only grouping for the Audio Mixer window; harmless if the internal view API changes.
            try
            {
                // A mixer created from script has no view at all, so AddGroupToCurrentView indexed an empty array and the
                // Audio Mixer window showed no groups. Give it one view first.
                PropertyInfo viewsProp = ctrlT.GetProperty("views", Any);
                if (viewsProp != null && (!(viewsProp.GetValue(controller) is Array views) || views.Length == 0))
                {
                    Type viewT = ctrlT.Assembly.GetType("UnityEditor.Audio.MixerGroupView");
                    if (viewT != null)
                    {
                        object view = Activator.CreateInstance(viewT);
                        viewT.GetField("name", Any)?.SetValue(view, "View");
                        viewT.GetField("guids", Any)?.SetValue(view, Array.CreateInstance(typeof(GUID), 0));
                        Array one = Array.CreateInstance(viewT, 1);
                        one.SetValue(view, 0);
                        viewsProp.SetValue(controller, one);
                        ctrlT.GetProperty("currentViewIndex", Any)?.SetValue(controller, 0);
                    }
                }

                ctrlT.GetMethod("SanitizeGroupViews", Any)?.Invoke(controller, null);
                foreach (object g in new[] { sfx, ui, amb, ext }) ctrlT.GetMethod("AddGroupToCurrentView", Any)?.Invoke(controller, new[] { g });
            }
            catch (Exception e)
            {
                Debug.LogWarning("[AGENT] mixer view setup skipped: " + e.GetBaseException().Message);
            }

            EditorUtility.SetDirty((Object)controller);
            AssetDatabase.SaveAssets();
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(AudioAssets.MixerPath);
            BuildUtil.Log($"mixer: groups={mixer.FindMatchingGroups("Master").Length} snapshots={snapshots.Length}");
            return mixer;
        }

        private static void SetVolume(object controller, object group, object snapshot, float db)
        {
            group.GetType().GetMethod("SetValueForVolume", Any).Invoke(group, new[] { controller, snapshot, db });
        }

        private static void SetCutoff(object controller, object effect, object snapshot, float hz)
        {
            effect.GetType().GetMethod("SetValueForParameter", Any).Invoke(effect, new[] { controller, snapshot, "Cutoff freq", hz });
        }
    }
}

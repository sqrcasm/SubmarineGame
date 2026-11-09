using System.IO;
using UnityEditor;
using UnityEngine;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Import rules for the generated Blender art (Art/BlenderSource/scripts). Keeps FBX imports deterministic:
    /// metric scale, Blender-authored normals, library materials remapped by name, *_COL children turned into colliders,
    /// lightmap UVs for static (station/environment/prop) geometry only.
    /// </summary>
    public class ArtImportPostprocessor : AssetPostprocessor
    {
        public const string MaterialFolder = "Assets/Art/Materials";

        private static readonly string[] ManagedRoots =
        {
            "Assets/Art/Kit/", "Assets/Art/Props/", "Assets/Art/Environment/", "Assets/Art/Submarine/Explorer/",
            "Assets/Art/Characters/Diver/", "Assets/Art/Chapel/", "Assets/Art/_Test/"
        };

        private static bool IsManaged(string path)
        {
            foreach (string root in ManagedRoots)
            {
                if (path.StartsWith(root, System.StringComparison.Ordinal)) return true;
            }

            return false;
        }

        private static bool IsStaticGeometry(string path)
        {
            return path.StartsWith("Assets/Art/Kit/") || path.StartsWith("Assets/Art/Environment/") || path.StartsWith("Assets/Art/Props/");
        }

        private void OnPreprocessModel()
        {
            if (!IsManaged(assetPath)) return;
            var importer = (ModelImporter)assetImporter;
            bool isCharacter = assetPath.StartsWith("Assets/Art/Characters/");

            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importVisibility = false;
            importer.importBlendShapes = isCharacter;
            importer.isReadable = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.optimizeMeshPolygons = true;
            importer.optimizeMeshVertices = true;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.addCollider = false;

            if (!isCharacter)
            {
                importer.animationType = ModelImporterAnimationType.None;
                importer.importAnimation = false;
            }

            // The open-water seabed and rocks are lit by probes and the sub's realtime lights. Lightmapping a square
            // kilometre of silt would need tens of millions of texels, so they get no lightmap UVs. The chapel (Art/Chapel)
            // is lit only by what divers carry and is rebuilt without a re-bake (D-108), so it gets none either.
            bool lightmapped = IsStaticGeometry(assetPath) && !assetPath.StartsWith("Assets/Art/Environment/");
            importer.generateSecondaryUV = lightmapped;
            if (lightmapped)
            {
                importer.secondaryUVHardAngle = 70f;
                importer.secondaryUVMarginMethod = ModelImporterSecondaryUVMarginMethod.Calculate;
                importer.secondaryUVMinLightmapResolution = 8f;
                importer.secondaryUVMinObjectScale = 1f;
            }
        }

        private void OnPostprocessModel(GameObject root)
        {
            if (!IsManaged(assetPath)) return;

            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                string name = t.name;
                if (name.EndsWith("_COL") || name.Contains("_COL_") || name.EndsWith("_TRIGGER"))
                {
                    var filter = t.GetComponent<MeshFilter>();
                    if (filter == null || filter.sharedMesh == null) continue;
                    var col = t.gameObject.AddComponent<MeshCollider>();
                    col.sharedMesh = filter.sharedMesh;
                    col.isTrigger = name.EndsWith("_TRIGGER");
                    Object.DestroyImmediate(t.GetComponent<MeshRenderer>());
                    Object.DestroyImmediate(filter);
                    continue;
                }

                var renderer = t.GetComponent<Renderer>();
                if (renderer == null) continue;
                Material[] mats = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    Material library = LoadLibraryMaterial(mats[i].name);
                    if (library == null) continue;
                    mats[i] = library;
                    changed = true;
                }

                if (changed) renderer.sharedMaterials = mats;
            }
        }

        public static Material LoadLibraryMaterial(string name)
        {
            // Blender may suffix duplicates (".001"); strip it so names stay the contract.
            int dot = name.IndexOf('.');
            if (dot > 0) name = name.Substring(0, dot);
            return AssetDatabase.LoadAssetAtPath<Material>(Path.Combine(MaterialFolder, name + ".mat").Replace('\\', '/'));
        }
    }
}

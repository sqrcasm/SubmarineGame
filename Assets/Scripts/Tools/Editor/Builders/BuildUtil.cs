using System.IO;
using UnityEditor;
using UnityEngine;

namespace SubGame.EditorTools
{
    /// <summary>Shared helpers for the content builders (folders, assets, serialized fields, hierarchy search).</summary>
    public static class BuildUtil
    {
        public static void Log(string message) => Debug.Log("[AGENT] " + message);

        public static void EnsureFolder(string path)
        {
            path = path.Replace('\\', '/').TrimEnd('/');
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        /// <summary>Loads the asset at <paramref name="path"/> or creates it; keeps GUIDs stable across rebuilds.</summary>
        public static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            EnsureFolder(Path.GetDirectoryName(path));
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        public static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null) Debug.LogWarning("[AGENT] missing asset " + path);
            return asset;
        }

        public static void Set(Object target, string property, Object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(property);
            if (p == null)
            {
                Debug.LogWarning($"[AGENT] {target.GetType().Name}.{property} not found");
                return;
            }

            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void SetFloat(Object target, string property, float value)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(property);
            if (p == null)
            {
                Debug.LogWarning($"[AGENT] {target.GetType().Name}.{property} not found");
                return;
            }

            p.floatValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void SetInt(Object target, string property, int value)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(property);
            if (p == null)
            {
                Debug.LogWarning($"[AGENT] {target.GetType().Name}.{property} not found");
                return;
            }

            if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = value != 0;
            else if (p.propertyType == SerializedPropertyType.Enum) p.enumValueIndex = value;
            else p.intValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void SetBool(Object target, string property, bool value) => SetInt(target, property, value ? 1 : 0);

        public static void SetString(Object target, string property, string value)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(property);
            if (p == null)
            {
                Debug.LogWarning($"[AGENT] {target.GetType().Name}.{property} not found");
                return;
            }

            p.stringValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void SetVector3(Object target, string property, Vector3 value)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(property);
            if (p == null)
            {
                Debug.LogWarning($"[AGENT] {target.GetType().Name}.{property} not found");
                return;
            }

            p.vector3Value = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void SetArray(Object target, string property, Object[] values)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(property);
            if (p == null || !p.isArray)
            {
                Debug.LogWarning($"[AGENT] {target.GetType().Name}.{property} not found / not an array");
                return;
            }

            p.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform t = FindDeep(root.GetChild(i), name);
                if (t != null) return t;
            }

            return null;
        }

        public static Transform Require(Transform root, string name)
        {
            Transform t = FindDeep(root, name);
            if (t == null) Debug.LogError("[AGENT] missing child '" + name + "' under " + root.name);
            return t;
        }

        public static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform) SetLayerRecursive(child.gameObject, layer);
        }

        public static T GetOrAdd<T>(GameObject go) where T : Component
        {
            var c = go.GetComponent<T>();
            return c != null ? c : go.AddComponent<T>();
        }

        /// <summary>Box collider fitted to the object's own mesh bounds (local space), optionally padded.</summary>
        public static BoxCollider FitBox(GameObject go, float pad = 0f, float minSize = 0f)
        {
            var mf = go.GetComponent<MeshFilter>();
            var box = GetOrAdd<BoxCollider>(go);
            if (mf != null && mf.sharedMesh != null)
            {
                Bounds b = mf.sharedMesh.bounds;
                Vector3 size = b.size + Vector3.one * (pad * 2f);
                size = Vector3.Max(size, Vector3.one * minSize);
                box.center = b.center;
                box.size = size;
            }

            return box;
        }
    }
}

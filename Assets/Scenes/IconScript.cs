using System.IO;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

public class IconGenerator : MonoBehaviour
{
    [SerializeField] private Camera targetCamera;
    [SerializeField] private string iconName = "NewIcon";

    [ContextMenu("Take Screenshot Now")]
    public void CaptureIconFromInspector()
    {
        string folderPath = Path.Combine(Application.dataPath, "Icons");
        if (!Directory.Exists(folderPath))
        {
            Directory.CreateDirectory(folderPath);
        }

        string fullPath = Path.Combine(folderPath, $"{iconName}.png");
        TakeScreenshot(fullPath);
    }

    public void TakeScreenshot(string fullPath)
    {
        if (targetCamera == null)
        {
            targetCamera = GetComponent<Camera>();
        }

        RenderTexture rt = new RenderTexture(256, 256, 24);
        targetCamera.targetTexture = rt;
        Texture2D screenShot = new Texture2D(256, 256, TextureFormat.RGBA32, false);
        targetCamera.Render();

        RenderTexture.active = rt;
        screenShot.ReadPixels(new Rect(0, 0, 256, 256), 0, 0);
        targetCamera.targetTexture = null;
        RenderTexture.active = null;

        if (Application.isEditor)
        {
            DestroyImmediate(rt);
        }
        else
        {
            Destroy(rt);
        }

        byte[] bytes = screenShot.EncodeToPNG();
        File.WriteAllBytes(fullPath, bytes);

#if UNITY_EDITOR
        AssetDatabase.Refresh();

        // Convert absolute path to relative Unity path (Assets/Icons/...)
        string relativePath = "Assets" + fullPath.Substring(Application.dataPath.Length);

        // Automatically set the texture import settings to Sprite (2D and UI)
        TextureImporter importer = AssetImporter.GetAtPath(relativePath) as TextureImporter;
        if (importer != null)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.SaveAndReimport();
        }
#endif
    }
}
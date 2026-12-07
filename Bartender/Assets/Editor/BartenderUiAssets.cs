using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

/// <summary>Imports the UI sprites as 9-sliced sprites and builds the TextMeshPro font assets used by the HUD and menus.</summary>
public static class BartenderUiAssets
{
    const string SpriteFolder = "Assets/Resources/UI/";
    const string FontOut = "Assets/Resources/Fonts/";

    [MenuItem("Bartender/Preparar interfaz (fuentes y sprites)")]
    public static void Run()
    {
        ImportSprite("panel_round.png", 56);
        ImportSprite("panel_outline.png", 56);
        ImportSprite("button_round.png", 48);
        ImportSprite("bar_round.png", 15);
        ImportSprite("slot_round.png", 26);
        ImportSprite("circle.png", 0);
        ImportSprite("heart.png", 0);
        Directory.CreateDirectory(FontOut);
        BuildFont("Assets/Fonts/LilitaOne-Regular.ttf", "Titulos SDF");
        BuildFont("Assets/Fonts/Ubuntu-Bold.ttf", "Texto SDF");
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("Bartender: interfaz lista (sprites + fuentes).");
    }

    // Command line: -executeMethod BartenderUiAssets.RunBatch
    public static void RunBatch() => Run();

    static void ImportSprite(string file, int border)
    {
        string path = SpriteFolder + file;
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) { Debug.LogError("Bartender: falta " + path); return; }
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spriteBorder = new Vector4(border, border, border, border);
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
    }

    static void BuildFont(string ttfPath, string assetName)
    {
        string path = FontOut + assetName + ".asset";
        if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
        var font = AssetDatabase.LoadAssetAtPath<Font>(ttfPath);
        if (font == null) { Debug.LogError("Bartender: falta la fuente " + ttfPath); return; }

        var asset = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
        asset.name = assetName;
        AssetDatabase.CreateAsset(asset, path);
        // Atlas and material live inside the font asset file.
        asset.material.name = assetName + " Material";
        AssetDatabase.AddObjectToAsset(asset.material, asset);
        for (int i = 0; i < asset.atlasTextures.Length; i++)
        {
            asset.atlasTextures[i].name = assetName + " Atlas " + i;
            AssetDatabase.AddObjectToAsset(asset.atlasTextures[i], asset);
        }

        const string chars = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~áéíóúüñÁÉÍÓÚÜÑ¡¿°ºª…—–·•×÷%";
        asset.TryAddCharacters(chars, out string missing);
        if (!string.IsNullOrEmpty(missing)) Debug.LogWarning($"Bartender: {assetName} no tiene los caracteres: {missing}");
        EditorUtility.SetDirty(asset);
    }
}

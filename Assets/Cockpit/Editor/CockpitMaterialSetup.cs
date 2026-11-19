// Cockpit (bathyscaphe) – automatic import setup for Unity (Built-in RP and URP).
// Put this file into any "Editor" folder inside Assets (e.g. Assets/Cockpit/Editor/).
// Menu:  Tools > Cockpit > Setup Cockpit Import
#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class CockpitMaterialSetup
{
    class Def
    {
        public string mat;          // material name inside the FBX
        public string tex;          // texture set prefix (T_<tex>_BaseColor ...) or null
        public Color baseColor = Color.white;
        public float metallic, smoothness = 0.5f;
        public Color emission = Color.black;   // linear HDR colour (colour * intensity)
        public string emissionTex;  // full texture name or null
        public string baseTex;      // full texture name for base map (when no PBR set)
        public bool transparent;
        public float alpha = 1f;
    }

    static readonly Def[] Defs =
    {
        new Def { mat = "M_Hull_Paint",  tex = "Hull_Paint" },
        new Def { mat = "M_Hull_Dark",   tex = "Hull_Dark" },
        new Def { mat = "M_Aluminum",    tex = "Aluminum" },
        new Def { mat = "M_Steel",       tex = "Steel" },
        new Def { mat = "M_Rubber",      tex = "Rubber" },
        new Def { mat = "M_Leather",     tex = "Leather" },
        new Def { mat = "M_Floor_Plate", tex = "Floor_Plate" },
        new Def { mat = "M_Emit_Cyan",  baseColor = new Color(0.02f, 0.02f, 0.02f), smoothness = 0.7f, emission = new Color(0.10f, 0.75f, 1.00f) * 4f },
        new Def { mat = "M_Emit_Amber", baseColor = new Color(0.02f, 0.02f, 0.02f), smoothness = 0.7f, emission = new Color(1.00f, 0.45f, 0.05f) * 3f },
        new Def { mat = "M_Emit_Green", baseColor = new Color(0.02f, 0.02f, 0.02f), smoothness = 0.7f, emission = new Color(0.15f, 1.00f, 0.35f) * 2.5f },
        new Def { mat = "M_Screen_Radar",   baseColor = new Color(0.01f, 0.015f, 0.02f), smoothness = 0.92f, emission = Color.white * 1.6f, emissionTex = "T_Screen_Radar_Emission" },
        new Def { mat = "M_Screen_Status",  baseColor = new Color(0.01f, 0.015f, 0.02f), smoothness = 0.92f, emission = Color.white * 1.6f, emissionTex = "T_Screen_Status_Emission" },
        new Def { mat = "M_Screen_Locator", baseColor = new Color(0.01f, 0.015f, 0.02f), smoothness = 0.92f, emission = Color.white * 1.6f, emissionTex = "T_Screen_Locator_Emission" },
        new Def { mat = "M_Gauge_Face", baseTex = "T_Gauge_Face_BaseColor", smoothness = 0.65f, emission = Color.white * 0.15f, emissionTex = "T_Gauge_Face_BaseColor" },
        new Def { mat = "M_Paint_Red",  baseColor = new Color(0.65f, 0.03f, 0.02f), smoothness = 0.65f },
        new Def { mat = "M_Glass",      baseColor = new Color(0.75f, 0.90f, 0.95f), smoothness = 0.97f, transparent = true, alpha = 0.18f },
    };

    [MenuItem("Tools/Cockpit/Setup Cockpit Import")]
    public static void Run()
    {
        string fbxPath = FindFbx();
        if (fbxPath == null)
        {
            EditorUtility.DisplayDialog("Cockpit", "Cockpit.fbx not found. Select it in the Project window and run again.", "OK");
            return;
        }
        string root = Path.GetDirectoryName(fbxPath).Replace('\\', '/');
        string texDir = root + "/Textures";
        string matDir = root + "/Materials";
        if (!AssetDatabase.IsValidFolder(matDir)) AssetDatabase.CreateFolder(root, "Materials");

        FixTextures(texDir);

        var rp = GraphicsSettings.currentRenderPipeline;
        string rpName = rp == null ? "" : rp.GetType().Name;
        bool urp = rpName.Contains("Universal");
        if (rp != null && !urp)
            Debug.LogWarning("[Cockpit] Render pipeline '" + rpName + "' is not URP/Built-in. Materials are created for Built-in 'Standard'; convert them with your pipeline's material upgrader.");

        var mats = new Dictionary<string, Material>();
        foreach (var d in Defs)
            mats[d.mat] = BuildMaterial(d, texDir, matDir, urp);

        var imp = (ModelImporter)AssetImporter.GetAtPath(fbxPath);
        imp.globalScale = 1f;
        imp.useFileScale = true;
#if UNITY_2020_1_OR_NEWER
        imp.bakeAxisConversion = true;         // root gets rotation 0,0,0 instead of -90 on X
#endif
        imp.importNormals = ModelImporterNormals.Import;
        imp.importTangents = ModelImporterTangents.CalculateMikk;
        imp.generateSecondaryUV = true;        // lightmap UVs (UV2)
        imp.importAnimation = false;
        imp.importCameras = false;
        imp.importLights = false;
        imp.animationType = ModelImporterAnimationType.None;
        imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        foreach (var kv in mats)
            imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
        imp.SaveAndReimport();
        AssetDatabase.SaveAssets();
        Debug.Log("[Cockpit] Import setup done (" + (urp ? "URP Lit" : "Built-in Standard") + "). Materials: " + matDir);
    }

    static string FindFbx()
    {
        var sel = Selection.activeObject;
        if (sel != null)
        {
            string p = AssetDatabase.GetAssetPath(sel);
            if (p.ToLower().EndsWith(".fbx")) return p;
        }
        foreach (var guid in AssetDatabase.FindAssets("Cockpit t:Model"))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            if (Path.GetFileName(p) == "Cockpit.fbx") return p;
        }
        return null;
    }

    static void FixTextures(string texDir)
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { texDir }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            var ti = AssetImporter.GetAtPath(p) as TextureImporter;
            if (ti == null) continue;
            string n = Path.GetFileNameWithoutExtension(p);
            bool changed = false;
            if (n.EndsWith("_Normal") && ti.textureType != TextureImporterType.NormalMap)
            { ti.textureType = TextureImporterType.NormalMap; changed = true; }
            if (n.EndsWith("_MetallicSmoothness") && ti.sRGBTexture)
            { ti.sRGBTexture = false; ti.alphaSource = TextureImporterAlphaSource.FromInput; ti.alphaIsTransparency = false; changed = true; }
            var wrap = (n.Contains("Screen") || n.Contains("Gauge")) ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            if (ti.wrapMode != wrap) { ti.wrapMode = wrap; changed = true; }
            if (ti.anisoLevel < 4) { ti.anisoLevel = 4; changed = true; }
            if (changed) ti.SaveAndReimport();
        }
    }

    static Texture2D Tex(string dir, string name)
    {
        return name == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/" + name + ".png");
    }

    static Material BuildMaterial(Def d, string texDir, string matDir, bool urp)
    {
        string path = matDir + "/" + d.mat + ".mat";
        var shader = Shader.Find(urp ? "Universal Render Pipeline/Lit" : "Standard");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        else m.shader = shader;

        Texture2D baseMap = d.tex != null ? Tex(texDir, "T_" + d.tex + "_BaseColor") : Tex(texDir, d.baseTex);
        Texture2D msMap = d.tex != null ? Tex(texDir, "T_" + d.tex + "_MetallicSmoothness") : null;
        Texture2D nMap = d.tex != null ? Tex(texDir, "T_" + d.tex + "_Normal") : null;
        Texture2D eMap = Tex(texDir, d.emissionTex);
        Color col = d.baseColor; col.a = d.alpha;

        string baseProp = urp ? "_BaseMap" : "_MainTex";
        string colProp = urp ? "_BaseColor" : "_Color";
        m.SetTexture(baseProp, baseMap);
        m.SetColor(colProp, col);
        if (urp) { m.SetTexture("_MainTex", baseMap); m.SetColor("_Color", col); }

        if (msMap != null)
        {
            m.SetTexture("_MetallicGlossMap", msMap);
            m.EnableKeyword(urp ? "_METALLICSPECGLOSSMAP" : "_METALLICGLOSSMAP");
            m.SetFloat("_Metallic", 1f);
            if (urp) { m.SetFloat("_Smoothness", 1f); m.SetFloat("_SmoothnessTextureChannel", 0f); }
            else { m.SetFloat("_GlossMapScale", 1f); m.SetFloat("_SmoothnessTextureChannel", 0f); }
        }
        else
        {
            m.SetTexture("_MetallicGlossMap", null);
            m.DisableKeyword("_METALLICSPECGLOSSMAP"); m.DisableKeyword("_METALLICGLOSSMAP");
            m.SetFloat("_Metallic", d.metallic);
            m.SetFloat(urp ? "_Smoothness" : "_Glossiness", d.smoothness);
        }

        if (nMap != null) { m.SetTexture("_BumpMap", nMap); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
        else { m.SetTexture("_BumpMap", null); m.DisableKeyword("_NORMALMAP"); }

        if (d.emission.maxColorComponent > 0f)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", d.emission);
            m.SetTexture("_EmissionMap", eMap);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        else
        {
            m.DisableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", Color.black);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        }

        if (d.transparent) MakeTransparent(m, urp);

        EditorUtility.SetDirty(m);
        return m;
    }

    static void MakeTransparent(Material m, bool urp)
    {
        if (urp)
        {
            m.SetFloat("_Surface", 1f);            // Transparent
            m.SetFloat("_Blend", 0f);              // Alpha
            m.SetFloat("_Cull", (float)CullMode.Back);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_ReceiveShadows", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHATEST_ON");
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.renderQueue = (int)RenderQueue.Transparent;
        }
        else
        {
            m.SetFloat("_Mode", 3f);               // Transparent (premultiplied: keeps reflections)
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.One);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.DisableKeyword("_ALPHATEST_ON");
            m.DisableKeyword("_ALPHABLEND_ON");
            m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = (int)RenderQueue.Transparent;
        }
    }
}
#endif

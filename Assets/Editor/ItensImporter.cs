using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Rendering.Universal.ShaderGUI;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Configura os itens exportados do Blender em Assets/Itens: importacao das texturas e FBX,
/// materiais URP Lit e prefabs prontos (agarraveis com a pose da opcao A, exceto a Silhueta).
/// Pode ser rodado de novo sempre que um FBX ou textura for substituido.
/// </summary>
public static class ItensImporter
{
    const string Root = "Assets/Itens";
    const string PrefabDir = Root + "/Prefabs";
    const float MinColliderSize = 0.012f;
    const string Caderno = "Caderno";

    enum Surface { Opaque, Cutout, Transparent }

    class MatSpec
    {
        public string item, name, texPrefix;
        public Surface surface;
        public bool doubleSided;
        public Color color = Color.white;   // linear, como no Blender
        public float smoothness = 1f;       // multiplica o alpha do MetallicSmoothness quando ha textura
        public float alpha = 1f;
    }

    static readonly MatSpec[] Mats =
    {
        new MatSpec { item = "Bilhete",  name = "M_Bilhete_Paper",    texPrefix = "Bilhete",          surface = Surface.Cutout, doubleSided = true },
        new MatSpec { item = "Caderno",  name = "M_Caderno_Leather",  texPrefix = "Caderno_Leather" },
        new MatSpec { item = "Caderno",  name = "M_Caderno_Paper",    texPrefix = "Caderno_Paper",    smoothness = 0.15f },
        new MatSpec { item = "Caderno",  name = "M_Caderno_Page1",    texPrefix = "Caderno_Page1",    smoothness = 0.15f },
        new MatSpec { item = "Caderno",  name = "M_Caderno_Page2",    texPrefix = "Caderno_Page2",    smoothness = 0.15f },
        new MatSpec { item = "Caderno",  name = "M_Caderno_Page3",    texPrefix = "Caderno_Page3",    smoothness = 0.15f },
        new MatSpec { item = "Caderno",  name = "M_Caderno_Page4",    texPrefix = "Caderno_Page4",    smoothness = 0.15f },
        new MatSpec { item = "Caderno",  name = "M_Caderno_Page5",    texPrefix = "Caderno_Page5",    smoothness = 0.15f },
        new MatSpec { item = "Caderno",  name = "M_Caderno_Page6",    texPrefix = "Caderno_Page6",    smoothness = 0.15f },
        new MatSpec { item = "Caderno",  name = "M_Caderno_Check",    texPrefix = "Caderno_Check",    surface = Surface.Transparent, smoothness = 0.4f },
        new MatSpec { item = "Bule",     name = "M_Bule_Body",        texPrefix = "Bule_Body" },
        new MatSpec { item = "Bule",     name = "M_Bule_Ebony",       texPrefix = "Bule_Wood" },
        new MatSpec { item = "Bule",     name = "M_Bule_Lid",         texPrefix = "Bule_Lid" },
        new MatSpec { item = "Bule",     name = "M_Bule_MetalTile",   texPrefix = "Bule_MetalTile" },
        new MatSpec { item = "Bule",     name = "M_Bule_Spout",       texPrefix = "Bule_Spout" },
        new MatSpec { item = "Carta",    name = "M_Carta_Paper",      texPrefix = "Carta_Paper",      doubleSided = true },
        new MatSpec { item = "Carta",    name = "M_Carta_Wax",        texPrefix = "Carta_Wax" },
        new MatSpec { item = "Diario",   name = "M_Diary_Brass",      texPrefix = "Diary_Brass" },
        new MatSpec { item = "Diario",   name = "M_Diary_Leather",    texPrefix = "Diary_Leather" },
        new MatSpec { item = "Diario",   name = "M_Diary_Pages",      texPrefix = "Diary_Pages" },
        new MatSpec { item = "Diario",   name = "M_Diary_Ribbon",     texPrefix = "Diary_Ribbon",     surface = Surface.Cutout, doubleSided = true },
        new MatSpec { item = "Frasco",   name = "M_Frasco_Cork",      texPrefix = "Frasco_Cork" },
        new MatSpec { item = "Frasco",   name = "M_Frasco_Glass",     texPrefix = "Frasco_Glass",     surface = Surface.Transparent, alpha = 0.4f },
        new MatSpec { item = "Frasco",   name = "M_Frasco_Label",     texPrefix = "Frasco_Label",     surface = Surface.Cutout, doubleSided = true },
        new MatSpec { item = "Frasco",   name = "M_Frasco_Wax",       texPrefix = "Frasco_Wax" },
        new MatSpec { item = "Frasco",   name = "M_Frasco_Liquid",    color = new Color(0.045f, 0.005f, 0.06f), smoothness = 0.95f },
        new MatSpec { item = "Frasco",   name = "M_Frasco_AirBubble", surface = Surface.Transparent, color = new Color(0.8f, 0.8f, 0.8f), smoothness = 0.95f, alpha = 0.2f },
        new MatSpec { item = "Livro",    name = "M_Livro_Brass",      texPrefix = "Livro_Brass" },
        new MatSpec { item = "Livro",    name = "M_Livro_Leather",    texPrefix = "Livro_Leather" },
        new MatSpec { item = "Livro",    name = "M_Livro_Pages",      texPrefix = "Livro_Pages" },
        new MatSpec { item = "Luvas",    name = "M_Luva_Direita",    texPrefix = "Luva_Direita" },
        new MatSpec { item = "Luvas",    name = "M_Luva_Esquerda",    texPrefix = "Luva_Esquerda" },
        new MatSpec { item = "Luvas",    name = "M_Luvas_Lining",     color = new Color(0.045f, 0.028f, 0.018f), smoothness = 0.1f },
        new MatSpec { item = "Silhueta", name = "M_Chalk_White",      color = new Color(0.86f, 0.86f, 0.84f), smoothness = 0.05f },
    };

    // item -> massa em kg (0 = nao agarravel)
    static readonly Dictionary<string, float> Items = new Dictionary<string, float>
    {
        { "Bilhete", 0.02f }, { "Bule", 0.8f }, { "Caderno", 0.3f }, { "Carta", 0.05f }, { "Diario", 0.4f },
        { "Frasco", 0.15f }, { "Livro", 1.2f }, { "Luvas", 0.2f }, { "Silhueta", 0f },
    };

    // Quando preenchido, so esse item e reprocessado (os outros ficam como estao)
    static string only;

    static bool Skip(string item) => only != null && item != only;

    [MenuItem("Tools/Itens/Configurar so o caderno")]
    public static void RunCaderno()
    {
        only = Caderno;
        try { Run(); }
        finally { only = null; }
    }

    [MenuItem("Tools/Itens/Configurar itens do Blender")]
    public static void Run()
    {
        AssetDatabase.Refresh();
        ConfigureTextures();
        var materials = CreateMaterials();
        ConfigureModels(materials);
        CreatePrefabs();
        AssetDatabase.SaveAssets();
        Debug.Log("[ItensImporter] Concluido.");
    }

    static void ConfigureTextures()
    {
        foreach (var path in Directory.GetFiles(Root, "*.png", SearchOption.AllDirectories).Select(p => p.Replace('\\', '/')))
        {
            if (Skip(path.Split('/')[2])) continue;
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            var file = Path.GetFileNameWithoutExtension(path);
            ti.textureType = file.EndsWith("_Normal") ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = file.EndsWith("_BaseColor");
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.mipmapEnabled = true;
            ti.maxTextureSize = 2048;
            ti.SaveAndReimport();
        }
    }

    static Dictionary<string, Material> CreateMaterials()
    {
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var result = new Dictionary<string, Material>();
        foreach (var s in Mats)
        {
            if (Skip(s.item)) continue;
            var dir = $"{Root}/{s.item}/Materials";
            Directory.CreateDirectory(dir);
            var path = $"{dir}/{s.name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(lit);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = lit;

            var c = s.color.gamma;
            c.a = s.alpha;
            mat.SetColor("_BaseColor", c);
            mat.SetFloat("_Smoothness", s.smoothness);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_SmoothnessTextureChannel", 0f);
            if (s.texPrefix != null)
            {
                var tex = $"{Root}/{s.item}/Textures/{s.texPrefix}";
                mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tex + "_BaseColor.png"));
                mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tex + "_Normal.png"));
                mat.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tex + "_MetallicSmoothness.png"));
            }

            mat.SetFloat("_Surface", s.surface == Surface.Transparent ? 1f : 0f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_AlphaClip", s.surface == Surface.Cutout ? 1f : 0f);
            mat.SetFloat("_Cutoff", 0.5f);
            mat.SetFloat("_Cull", s.doubleSided ? 0f : 2f);
            BaseShaderGUI.SetMaterialKeywords(mat, LitGUI.SetMaterialKeywords);
            EditorUtility.SetDirty(mat);
            result[s.name] = mat;
        }
        AssetDatabase.SaveAssets();
        return result;
    }

    static void ConfigureModels(Dictionary<string, Material> materials)
    {
        foreach (var item in Items.Keys)
        {
            if (Skip(item)) continue;
            var path = $"{Root}/{item}/Models/{item}.fbx";
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            mi.importCameras = false;
            mi.importLights = false;
            mi.importVisibility = false;
            mi.importBlendShapes = item == Caderno;   // curvatura das paginas
            mi.importAnimation = false;
            // Sem rig a Unity importa malha com blend shape como MeshRenderer, que nao tem pesos
            mi.animationType = item == Caderno ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None;
            if (item == Caderno) mi.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
            mi.useFileScale = true;
            mi.globalScale = 1f;
            mi.addCollider = false;
            mi.isReadable = false;
            mi.importNormals = ModelImporterNormals.Import;
            mi.importTangents = ModelImporterTangents.CalculateMikk;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
            foreach (var s in Mats.Where(m => m.item == item))
                mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), s.name), materials[s.name]);
            mi.SaveAndReimport();
        }
    }

    static void CreatePrefabs()
    {
        Directory.CreateDirectory(PrefabDir);
        foreach (var kv in Items)
        {
            var item = kv.Key;
            if (Skip(item)) continue;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/{item}/Models/{item}.fbx");
            var root = new GameObject(item);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            inst.name = item + "_Model";

            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                var missing = r.sharedMaterials.Where(m => m == null || m.shader.name != "Universal Render Pipeline/Lit").ToList();
                if (missing.Count > 0) Debug.LogWarning($"[ItensImporter] {item}/{r.name}: material sem remap");
            }

            if (item == Caderno)
            {
                SetupCaderno(root, inst, kv.Value);
            }
            else if (kv.Value > 0f)
            {
                if (item == "Luvas")
                    foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
                        AddBox(mf.gameObject, mf.sharedMesh.bounds);
                else
                    AddBox(root, LocalBounds(root));

                var rb = root.AddComponent<Rigidbody>();
                rb.mass = kv.Value;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

                // Opcao A: o objeto mantem a pose em que foi pego (ver cena: 225 agarraveis iguais)
                var grab = root.AddComponent<XRGrabInteractable>();
                grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
                grab.useDynamicAttach = true;
                grab.matchAttachPosition = true;
                grab.matchAttachRotation = true;
            }
            else
            {
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
                    r.shadowCastingMode = ShadowCastingMode.Off;
            }

            var b = LocalBounds(root);
            Debug.Log($"[ItensImporter] {item}: tamanho {b.size.x:F3} x {b.size.y:F3} x {b.size.z:F3} m, centro {b.center}");
            PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/{item}.prefab");
            Object.DestroyImmediate(root);
        }
    }

    // O caderno fica na cintura do jogador (WaistHolsteredItem) e abre / vira paginas (InvestigationNotebook).
    // Diferente dos outros itens, o FBX mantem a hierarquia: capa e paginas com o pivo na encadernacao.
    static void SetupCaderno(GameObject root, GameObject model, float mass)
    {
        Transform Find(string name) => root.GetComponentsInChildren<Transform>(true).First(t => t.name == name);
        var back = Find("Caderno_BackCover");
        var spine = Find("Caderno_Spine");
        var front = Find("Caderno_FrontCover");
        var pages = root.GetComponentsInChildren<SkinnedMeshRenderer>(true)
            .Where(r => r.name.StartsWith("Caderno_Page_")).OrderBy(r => r.name).ToArray();

        // Frente da capa para +Z e encadernacao para +Y, com o centro do caderno fechado na origem do prefab
        var normal = front.TransformPoint(front.GetComponent<MeshFilter>().sharedMesh.bounds.center)
                   - back.TransformPoint(back.GetComponent<MeshFilter>().sharedMesh.bounds.center);
        var binding = pages[0].transform.position - back.TransformPoint(back.GetComponent<MeshFilter>().sharedMesh.bounds.center);
        binding = Vector3.ProjectOnPlane(binding, normal);
        model.transform.rotation = Quaternion.Inverse(Quaternion.LookRotation(normal, binding)) * model.transform.rotation;
        model.transform.position -= LocalBounds(root).center;

        // As marcas dos checkboxes vem todas no FBX; comecam desmarcadas
        foreach (var t in root.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Caderno_Check_")))
            t.gameObject.SetActive(false);

        foreach (var r in pages)
        {
            // A pagina curvada sai dos bounds da malha plana
            var lb = r.localBounds;
            lb.Expand(0.15f);
            r.localBounds = lb;
            Debug.Log($"[ItensImporter] {r.name}: shapes {string.Join(", ", Enumerable.Range(0, r.sharedMesh.blendShapeCount).Select(r.sharedMesh.GetBlendShapeName))}, rot local {r.transform.localEulerAngles}");
        }
        Debug.Log($"[ItensImporter] Caderno: {pages.Length} paginas, spine rot local {spine.localEulerAngles}, capa rot local {front.localEulerAngles}");

        // Folga no collider para ser facil de pegar na cintura
        var b = LocalBounds(root);
        var box = root.AddComponent<BoxCollider>();
        box.center = b.center;
        box.size = b.size + new Vector3(0.02f, 0.02f, 0.04f);

        // Nunca fica solto no mundo: ou esta na mao, ou esta voltando para a cintura
        var rb = root.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.isKinematic = true;
        rb.useGravity = false;

        var grab = root.AddComponent<XRGrabInteractable>();
        grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
        grab.useDynamicAttach = true;
        grab.matchAttachPosition = true;
        grab.matchAttachRotation = true;
        grab.throwOnDetach = false;

        var notebook = new SerializedObject(root.AddComponent<InvestigationNotebook>());
        notebook.FindProperty("spine").objectReferenceValue = spine;
        notebook.FindProperty("frontCover").objectReferenceValue = front;
        var list = notebook.FindProperty("pages");
        list.arraySize = pages.Length;
        for (int i = 0; i < pages.Length; i++)
            list.GetArrayElementAtIndex(i).objectReferenceValue = pages[i];
        notebook.ApplyModifiedPropertiesWithoutUndo();

        root.AddComponent<NotebookCheckboxes>();
        root.AddComponent<WaistHolsteredItem>();
    }

    static void AddBox(GameObject go, Bounds b)
    {
        var box = go.AddComponent<BoxCollider>();
        box.center = b.center;
        box.size = Vector3.Max(b.size, Vector3.one * MinColliderSize);
    }

    // Bounds de todas as malhas, no espaco local do root
    static Bounds LocalBounds(GameObject root)
    {
        var toRoot = root.transform.worldToLocalMatrix;
        Bounds? acc = null;
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
        {
            var mb = mf.sharedMesh.bounds;
            var m = toRoot * mf.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var p = m.MultiplyPoint3x4(corner);
                if (acc == null) acc = new Bounds(p, Vector3.zero);
                else { var a = acc.Value; a.Encapsulate(p); acc = a; }
            }
        }
        return acc ?? new Bounds();
    }
}

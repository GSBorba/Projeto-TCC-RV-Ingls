using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Rendering.Universal.ShaderGUI;
using UnityEngine;

/// <summary>
/// Configura os personagens (rigs do Mixamo) em Assets/Personagens: texturas, materiais URP Lit
/// no modo Specular, FBX como Humanoid, as animacoes (Idle e as sentadas do Mixamo, uma por
/// personagem em CharacterClips) com um Animator Controller por personagem, e os prefabs prontos.
/// As texturas BaseColor/SpecGloss sao montadas no Blender a partir dos diffuse/opacity/specular/gloss
/// originais (ver memoria do projeto). Pode ser rodado de novo sempre que algo for substituido.
/// </summary>
public static class PersonagensImporter
{
    const string Root = "Assets/Personagens";
    const string PrefabDir = Root + "/Prefabs";
    const string IdleFbx = Root + "/Animations/Idle.fbx";
    const string AnimDir = Root + "/Animations";

    // Os FBX do Mixamo guardam os valores em cm mas declaram metro: sem isso sairiam com 180 m
    const float FbxScale = 0.01f;

    // personagem -> animacao do Mixamo (FBX em Animations/, baixado pelo Gabriel). Todas sentadas.
    static readonly Dictionary<string, string> CharacterClips = new Dictionary<string, string>
    {
        { "CharlesMorgan", "Sitting Gun Motion" },
        { "ElizabethVane", "Sitting Talking Woman" },
        { "ThomasReed", "Sitting Talking" },
    };

    // Cards de cabelo/barba: recorte pelo alpha e duas faces
    static readonly HashSet<string> CutoutParts = new HashSet<string> { "Hair", "Beard", "Moustache" };

    [MenuItem("Tools/Personagens/Configurar personagens")]
    public static void Run()
    {
        AssetDatabase.Refresh();
        ConfigureTextures();
        ConfigureClip(IdleFbx, "Idle", sitting: false);   // em pe, gerado no Blender; fica disponivel
        foreach (var kv in CharacterClips)
        {
            var character = kv.Key;
            var clip = ConfigureClip($"{AnimDir}/{kv.Value}.fbx", kv.Value, sitting: true);
            var controller = CreateController(character, clip);
            var materials = CreateMaterials(character);
            ConfigureModel(character, materials);
            CreatePrefab(character, controller, sitting: true);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[PersonagensImporter] Concluido.");
    }

    static IEnumerable<string> Parts(string character) =>
        Directory.GetFiles($"{Root}/{character}/Textures", "*_BaseColor.png")
            .Select(p => Path.GetFileNameWithoutExtension(p))
            .Select(f => f.Substring(character.Length + 1, f.Length - character.Length - 1 - "_BaseColor".Length));

    static void ConfigureTextures()
    {
        foreach (var path in Directory.GetFiles(Root, "*.png", SearchOption.AllDirectories).Select(p => p.Replace('\\', '/')))
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            var file = Path.GetFileNameWithoutExtension(path);
            var normal = file.EndsWith("_Normal");
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = !normal;   // BaseColor e cor especular sao sRGB; o alpha (gloss/opacidade) e linear de qualquer jeito
            ti.alphaSource = normal ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = file.EndsWith("_BaseColor") && CutoutParts.Any(p => file.EndsWith($"_{p}_BaseColor"));
            ti.mipmapEnabled = true;
            ti.maxTextureSize = 1024;
            ti.SaveAndReimport();
        }
    }

    static Dictionary<string, Material> CreateMaterials(string character)
    {
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var dir = $"{Root}/{character}/Materials";
        Directory.CreateDirectory(dir);
        var result = new Dictionary<string, Material>();
        foreach (var part in Parts(character))
        {
            var path = $"{dir}/M_{character}_{part}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(lit);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = lit;

            var tex = $"{Root}/{character}/Textures/{character}_{part}";
            var cutout = CutoutParts.Contains(part);
            mat.SetFloat("_WorkflowMode", 0f);   // Specular
            mat.SetColor("_BaseColor", Color.white);
            mat.SetColor("_SpecColor", Color.white);
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tex + "_BaseColor.png"));
            mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tex + "_Normal.png"));
            mat.SetTexture("_SpecGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tex + "_SpecGloss.png"));
            mat.SetFloat("_SmoothnessTextureChannel", 0f);   // alpha do SpecGloss = gloss
            mat.SetFloat("_Smoothness", 1f);
            mat.SetFloat("_Surface", 0f);
            mat.SetFloat("_AlphaClip", cutout ? 1f : 0f);
            mat.SetFloat("_Cutoff", 0.4f);
            mat.SetFloat("_Cull", cutout ? 0f : 2f);
            BaseShaderGUI.SetMaterialKeywords(mat, LitGUI.SetMaterialKeywords);
            EditorUtility.SetDirty(mat);
            result[part] = mat;
        }
        AssetDatabase.SaveAssets();
        return result;
    }

    static void ConfigureModel(string character, Dictionary<string, Material> materials)
    {
        var path = $"{Root}/{character}/Models/{character}.fbx";
        var mi = (ModelImporter)AssetImporter.GetAtPath(path);
        mi.importCameras = false;
        mi.importLights = false;
        mi.importVisibility = false;
        mi.importBlendShapes = false;
        mi.importAnimation = false;   // o FBX so traz a T-pose; a animacao vem do Idle.fbx
        mi.animationType = ModelImporterAnimationType.Human;
        mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        mi.useFileScale = true;
        mi.globalScale = FbxScale;
        mi.isReadable = false;
        mi.importNormals = ModelImporterNormals.Import;
        mi.importTangents = ModelImporterTangents.CalculateMikk;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
        foreach (var kv in materials)   // materiais do FBX se chamam Body, Top, Hair...
            mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
        mi.SaveAndReimport();

        var avatar = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().FirstOrDefault();
        if (avatar == null || !avatar.isHuman)
            Debug.LogError($"[PersonagensImporter] {character}: avatar Humanoid nao foi criado");
    }

    /// <summary>
    /// Importa um FBX de animacao como Humanoid em loop, com a raiz presa (Bake Into Pose).
    /// Em pe a altura segue os pes; sentado segue a original, senao o Unity "apoia" o corpo
    /// nos pes e o quadril sai do assento.
    /// </summary>
    static AnimationClip ConfigureClip(string path, string clipName, bool sitting)
    {
        var mi = (ModelImporter)AssetImporter.GetAtPath(path);
        if (mi == null)
        {
            Debug.LogError($"[PersonagensImporter] animacao nao encontrada: {path}");
            return null;
        }
        mi.importCameras = false;
        mi.importLights = false;
        mi.importBlendShapes = false;
        mi.materialImportMode = ModelImporterMaterialImportMode.None;
        mi.animationType = ModelImporterAnimationType.Human;
        mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        mi.importAnimation = true;
        mi.useFileScale = true;
        mi.globalScale = 1f;   // Idle.fbx sai do Blender em metros; os do Mixamo "for Unity" ja vem certos
        mi.SaveAndReimport();   // gera os defaultClipAnimations

        var clips = mi.defaultClipAnimations;
        foreach (var c in clips)
        {
            c.name = clipName;
            c.loopTime = true;
            c.loopPose = !sitting;   // clips do Mixamo ja fecham o loop; loopPose forcaria um salto no fim
            c.lockRootRotation = true;
            c.lockRootHeightY = true;
            c.lockRootPositionXZ = true;
            c.keepOriginalOrientation = true;
            c.keepOriginalPositionY = sitting;
            c.heightFromFeet = !sitting;
            c.keepOriginalPositionXZ = true;
        }
        mi.clipAnimations = clips;
        mi.SaveAndReimport();

        var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
        var avatar = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().FirstOrDefault();
        if (clip == null) Debug.LogError($"[PersonagensImporter] {path} sem clip");
        if (avatar == null || !avatar.isHuman) Debug.LogError($"[PersonagensImporter] {path}: avatar Humanoid nao foi criado");
        return clip;
    }

    static AnimatorController CreateController(string character, AnimationClip clip)
    {
        var path = $"{AnimDir}/{character}.controller";
        AssetDatabase.DeleteAsset(path);
        var controller = AnimatorController.CreateAnimatorControllerAtPath(path);
        var state = controller.layers[0].stateMachine.AddState(clip != null ? clip.name : "Empty");
        state.motion = clip;
        return controller;
    }

    static void CreatePrefab(string character, AnimatorController controller, bool sitting)
    {
        Directory.CreateDirectory(PrefabDir);
        var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/{character}/Models/{character}.fbx");
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        inst.name = character;

        var animator = inst.GetComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

        var renderers = inst.GetComponentsInChildren<SkinnedMeshRenderer>();
        foreach (var r in renderers)
            if (r.sharedMaterials.Any(m => m == null || m.shader.name != "Universal Render Pipeline/Lit"))
                Debug.LogWarning($"[PersonagensImporter] {character}/{r.name}: material sem remap");

        // Colisor para o raio de teleporte nao atravessar o personagem. Os bounds sao da T-pose;
        // sentado a cabeca fica por volta de 1,3 m e os joelhos avancam para a frente (+Z).
        var height = renderers.Select(r => r.bounds.max.y).DefaultIfEmpty(1.8f).Max();
        var capsule = inst.AddComponent<CapsuleCollider>();
        capsule.height = sitting ? 1.35f : height;
        capsule.radius = sitting ? 0.3f : 0.25f;
        capsule.center = new Vector3(0f, capsule.height / 2f, sitting ? 0.15f : 0f);

        PoseAtClipStart(inst, controller);

        Debug.Log($"[PersonagensImporter] {character}: altura {height:F2} m, {renderers.Length} malha(s)");
        PrefabUtility.SaveAsPrefabAsset(inst, $"{PrefabDir}/{character}.prefab");
        Object.DestroyImmediate(inst);
    }

    /// <summary>
    /// Fora do Play o Animator nao roda e a cena mostraria a T-pose do FBX. Grava nos ossos do
    /// prefab o primeiro frame do clip, para o personagem aparecer ja na pose no Editor; no Play o
    /// Animator assume dali. O AnimationMode desfaz o que amostra ao sair, por isso a pose e
    /// copiada antes e reaplicada depois.
    /// </summary>
    static void PoseAtClipStart(GameObject inst, AnimatorController controller)
    {
        var clip = controller.layers[0].stateMachine.defaultState?.motion as AnimationClip;
        if (clip == null) return;

        var bones = inst.GetComponentsInChildren<Transform>(true).Where(t => t != inst.transform).ToArray();
        AnimationMode.StartAnimationMode();
        AnimationMode.BeginSampling();
        AnimationMode.SampleAnimationClip(inst, clip, 0f);
        AnimationMode.EndSampling();
        var pose = bones.Select(t => (t.localPosition, t.localRotation)).ToArray();
        AnimationMode.StopAnimationMode();

        for (int i = 0; i < bones.Length; i++)
            bones[i].SetLocalPositionAndRotation(pose[i].localPosition, pose[i].localRotation);
    }
}

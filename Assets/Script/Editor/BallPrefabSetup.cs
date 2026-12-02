using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// One-off tool: FoolsBall > Set Up Ball Prefabs. Puts the Fozball models on
/// the ball prefabs. Each prefab's own Mesh Filter and Mesh Renderer get the
/// model's mesh and a material made from the model, so there are no extra
/// child objects. Safe to run again. Delete this file when you are done.
///
/// The old base ball was Unity's 1 m sphere at scale 0.03. The models are
/// real size (1.8 cm radius), so the base goes to scale 1 and its collider
/// to 0.018. Big and Small keep the size their colliders had.
/// </summary>
public static class BallPrefabSetup
{
    const string ModelFolder = "Assets/Models/Balls";
    const string TextureFolder = "Assets/Models/Textures";
    const string MaterialFolder = "Assets/Material/Ball/Models";
    const string PrefabFolder = "Assets/Prefab/Balls";
    const string MisshapenPhysics = "Assets/Material/Ball/Physics/MisshapenBall.physicMaterial";
    const string MisshapenAugment = "Assets/Augments/Ball Augments/MisshapenBall.asset";

    const float BallRadius = 0.018f;
    const float BigScale = 0.055f / 0.03f;   // 1.833: the 6.6 cm its collider had
    const float SmallScale = 0.018f / 0.03f; // 0.6: the 2.2 cm its collider had

    struct Look { public Mesh mesh; public Material material; }

    [MenuItem("FoolsBall/Set Up Ball Prefabs")]
    static void Run()
    {
        if (!EditorUtility.DisplayDialog("Set Up Ball Prefabs",
                "This changes the ball prefabs in " + PrefabFolder + " and the Misshapen Ball augment, " +
                "and makes 3 new prefabs and the ball materials. Save your scene first. Continue?",
                "Set up", "Cancel"))
            return;

        if (!TryLook("Ball_Soccer", out Look soccer) || !TryLook("Ball_Bowling", out Look bowling) ||
            !TryLook("Ball_Bouncy", out Look bouncy) || !TryLook("Ball_Beach", out Look beach) ||
            !TryLook("Ball_Tennis", out Look tennis) || !TryLook("Ball_Peanut", out Look peanut) ||
            !TryLook("Ball_Lumpy", out Look lumpy) || !TryLook("Ball_Squircle", out Look squircle) ||
            !TryLook("Ball_Spiky", out Look spiky))
        {
            Debug.LogError("Ball setup stopped: a model is missing (see the error above). Nothing was changed.");
            return;
        }

        var physics = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(MisshapenPhysics);
        if (physics == null) Debug.LogWarning($"Ball setup: {MisshapenPhysics} not found; the misshapen colliders get no physics material.");

        // The base first: the variants read its new values.
        Edit("Ball", root =>
        {
            root.transform.localScale = Vector3.one;
            if (root.TryGetComponent(out SphereCollider sphere)) { sphere.radius = BallRadius; sphere.center = Vector3.zero; }
            SetLook(root, soccer);
        });
        Edit("HeavyBall", root => { root.transform.localScale = Vector3.one; SetLook(root, bowling); });
        Edit("BouncyBall", root => { root.transform.localScale = Vector3.one; SetLook(root, bouncy); });
        Edit("BigBall", root => { root.transform.localScale = Vector3.one * BigScale; SetLook(root, beach); });
        Edit("SmallBall", root => { root.transform.localScale = Vector3.one * SmallScale; SetLook(root, tennis); });

        // MisshapenBall becomes the peanut, and the base of the other shapes.
        // Its collider is the shape itself (convex), not the old capsule.
        Edit("MisshapenBall", root =>
        {
            root.transform.localScale = Vector3.one;
            foreach (CapsuleCollider c in root.GetComponents<CapsuleCollider>()) Object.DestroyImmediate(c);
            if (!root.TryGetComponent(out MeshCollider mc)) mc = root.AddComponent<MeshCollider>();
            mc.convex = true;
            mc.sharedMaterial = physics;
            SetShape(root, peanut);
        });

        GameObject lumpyBall = MakeVariant("MisshapenBall", "MisshapenLumpy", lumpy);
        GameObject squircleBall = MakeVariant("MisshapenBall", "MisshapenSquircle", squircle);
        GameObject spikyBall = MakeVariant("MisshapenBall", "MisshapenSpiky", spiky);

        var augment = AssetDatabase.LoadAssetAtPath<BallTypeAugment>(MisshapenAugment);
        if (augment != null)
        {
            augment.otherBallPrefabs = new[] { lumpyBall, squircleBall, spikyBall };
            EditorUtility.SetDirty(augment);
        }
        else Debug.LogWarning($"Ball setup: {MisshapenAugment} not found; set its Other Ball Prefabs by hand.");

        AssetDatabase.SaveAssets();
        Debug.Log("Ball setup done: Ball = soccer, HeavyBall = bowling, BouncyBall = bouncy, BigBall = beach, " +
                  "SmallBall = tennis, MisshapenBall = peanut (+ MisshapenLumpy, MisshapenSquircle, MisshapenSpiky).");
    }

    // ---------------- MODELS AND MATERIALS ----------------

    static bool TryLook(string model, out Look look)
    {
        look = default;
        string path = $"{ModelFolder}/{model}.fbx";
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        MeshFilter mf = asset != null ? asset.GetComponentInChildren<MeshFilter>() : null;
        if (mf == null || mf.sharedMesh == null)
        {
            Debug.LogError($"Ball setup: no mesh in {path}.");
            return false;
        }

        // Only the mesh goes on the ball, so the model's own transform is
        // lost. Its rotation does not matter for a ball; its scale does.
        Vector3 s = mf.transform.lossyScale;
        Bounds b = mf.sharedMesh.bounds;
        if (Mathf.Abs(s.x - 1f) > 0.01f || Mathf.Abs(s.y - 1f) > 0.01f || Mathf.Abs(s.z - 1f) > 0.01f)
            Debug.LogWarning($"Ball setup: {model} has scale {s} in its file; the ball uses the mesh at scale 1, so its size may be wrong.");
        float maxExtent = Mathf.Max(b.extents.x, b.extents.y, b.extents.z);
        if (maxExtent > BallRadius * 1.2f || maxExtent < BallRadius * 0.5f)
            Debug.LogWarning($"Ball setup: {model} reaches {maxExtent * 100f:0.##} cm from its centre; 1.8 cm was expected. Check the import Scale Factor.");

        look.mesh = mf.sharedMesh;
        look.material = MakeMaterial(model, mf.GetComponent<MeshRenderer>());
        return true;
    }

    // A material asset copied from the model's imported one (it cannot be
    // edited inside the FBX). An existing one is kept, so your changes stay;
    // only a missing colour texture is filled in.
    static Material MakeMaterial(string model, MeshRenderer source)
    {
        if (!AssetDatabase.IsValidFolder(MaterialFolder))
            AssetDatabase.CreateFolder("Assets/Material/Ball", "Models");

        string path = $"{MaterialFolder}/{model}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            Material imported = source != null ? source.sharedMaterial : null;
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            material = imported != null && (lit == null || imported.shader == lit) ? new Material(imported) : new Material(lit);
            material.name = model;
            AssetDatabase.CreateAsset(material, path);
        }

        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TextureFolder}/{model}_BaseColor.png");
        if (texture != null && material.HasProperty("_BaseMap") && material.GetTexture("_BaseMap") == null)
        {
            material.SetTexture("_BaseMap", texture);
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", texture);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
        }
        EditorUtility.SetDirty(material);
        return material;
    }

    // ---------------- PREFABS ----------------

    static void SetLook(GameObject root, Look look)
    {
        if (!root.TryGetComponent(out MeshFilter mf)) mf = root.AddComponent<MeshFilter>();
        if (!root.TryGetComponent(out MeshRenderer mr)) mr = root.AddComponent<MeshRenderer>();
        mf.sharedMesh = look.mesh;
        mr.sharedMaterials = new[] { look.material };
    }

    // The look, and the convex collider follows the mesh.
    static void SetShape(GameObject root, Look look)
    {
        SetLook(root, look);
        if (root.TryGetComponent(out MeshCollider mc)) mc.sharedMesh = look.mesh;
    }

    static void Edit(string prefab, System.Action<GameObject> edit)
    {
        string path = $"{PrefabFolder}/{prefab}.prefab";
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            edit(root);
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    // A variant of basePrefab with another shape. Made in a preview scene,
    // so the open scene is not touched.
    static GameObject MakeVariant(string basePrefab, string name, Look look)
    {
        string path = $"{PrefabFolder}/{name}.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
        {
            var baseAsset = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/{basePrefab}.prefab");
            Scene scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(baseAsset, scene);
                instance.name = name;
                PrefabUtility.SaveAsPrefabAsset(instance, path);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        Edit(name, root => SetShape(root, look));
        return AssetDatabase.LoadAssetAtPath<GameObject>(path);
    }
}

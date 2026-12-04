using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.UI;
using XRCourse;
using Object = UnityEngine.Object;

/// <summary>
/// One-click setup for Practice Exercises 1–3 (room + locomotion + grabbing, IK avatar, calculator UI).
/// Run the menu items in order: XR Course/1 → 2 → 3.
/// </summary>
public static class XRCourseSetup
{
    const string Root = "Assets/XRCourse";
    const string GeneratedDir = Root + "/Generated";
    const string ScenePath = "Assets/Scenes/XRCourseRoom.unity";
    const string XriPackage = "com.unity.xr.interaction.toolkit";

    /// <summary>When true (e.g. when driven by automation), messages go to the Console instead of modal dialogs.</summary>
    public static bool Silent;

    static void Notify(string title, string message, string ok)
    {
        if (Silent || Application.isBatchMode) Debug.Log($"[{title}] {message}");
        else EditorUtility.DisplayDialog(title, message, ok);
    }

    // ------------------------------------------------------------------ 1. Samples

    [MenuItem("XR Course/1. Import XR Interaction Toolkit Samples", priority = 1)]
    public static void ImportSamples()
    {
        var samples = UnityEditor.PackageManager.UI.Sample.FindByPackage(XriPackage, null).ToList();
        if (samples.Count == 0)
        {
            Notify("XR Course", "XR Interaction Toolkit samples not found. Is the package installed (Window > Package Manager)?", "OK");
            return;
        }

        var imported = new List<string>();
        foreach (var s in samples)
        {
            bool wanted = s.displayName.Contains("Starter Assets") || s.displayName.Contains("Simulator");
            if (!wanted) continue;
            if (!s.isImported)
                s.Import(UnityEditor.PackageManager.UI.Sample.ImportOptions.OverridePreviousImports);
            imported.Add(s.displayName);
        }
        AssetDatabase.Refresh();
        Debug.Log("[XR Course] Imported XRI samples: " + string.Join(", ", imported));
        Notify("XR Course", "Imported: " + string.Join(", ", imported) +
            "\n\nWait for scripts to finish compiling, then run 'XR Course/2. Configure OpenXR'.", "OK");
    }

    // ------------------------------------------------------------------ 2. OpenXR

    [MenuItem("XR Course/2. Configure OpenXR (Windows + Android)", priority = 2)]
    public static void ConfigureOpenXR()
    {
        var log = new List<string>();
        try
        {
            ConfigureLoaders(log);
            EnableOpenXRFeatures(log);
        }
        catch (Exception e)
        {
            log.Add("Failed: " + e.Message);
            Debug.LogException(e);
        }

        AssetDatabase.SaveAssets();
        Debug.Log("[XR Course] OpenXR setup:\n" + string.Join("\n", log));
        Notify("XR Course",
            string.Join("\n", log) +
            "\n\nNow open Edit > Project Settings > XR Plug-in Management > Project Validation and press 'Fix All' for both Windows and Android, then run 'XR Course/3. Build Course Scene'.",
            "OK");
        SettingsService.OpenProjectSettings("Project/XR Plug-in Management");
    }

    // XR Management APIs are called through reflection so that this file always compiles,
    // even if package versions change.
    static void ConfigureLoaders(List<string> log)
    {
        var perTargetType = FindType("UnityEditor.XR.Management.XRGeneralSettingsPerBuildTarget");
        var generalType = FindType("UnityEngine.XR.Management.XRGeneralSettings");
        var metadataStore = FindType("UnityEditor.XR.Management.Metadata.XRPackageMetadataStore");
        if (perTargetType == null || generalType == null || metadataStore == null)
        {
            log.Add("XR Plug-in Management not found – enable OpenXR manually.");
            return;
        }

        string key = (string)generalType.GetField("k_SettingsKey", BindingFlags.Public | BindingFlags.Static).GetValue(null);
        EditorBuildSettings.TryGetConfigObject(key, out Object perTarget);
        if (perTarget == null)
        {
            Directory.CreateDirectory("Assets/XR");
            perTarget = ScriptableObject.CreateInstance(perTargetType);
            AssetDatabase.CreateAsset(perTarget, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
            EditorBuildSettings.AddConfigObject(key, perTarget, true);
        }

        foreach (var group in new[] { BuildTargetGroup.Standalone, BuildTargetGroup.Android })
        {
            Invoke(perTarget, "HasSettingsForBuildTarget", group, out var hasSettings);
            if (!(hasSettings is true)) Invoke(perTarget, "CreateDefaultSettingsForBuildTarget", group, out _);
            Invoke(perTarget, "HasManagerSettingsForBuildTarget", group, out var hasManager);
            if (!(hasManager is true)) Invoke(perTarget, "CreateDefaultManagerSettingsForBuildTarget", group, out _);
            Invoke(perTarget, "ManagerSettingsForBuildTarget", group, out var manager);

            if (manager == null)
            {
                log.Add($"{group}: could not create XR settings – tick OpenXR manually.");
                continue;
            }

            var assign = metadataStore.GetMethod("AssignLoader", BindingFlags.Public | BindingFlags.Static);
            bool ok = assign != null && (bool)assign.Invoke(null, new object[] { manager, "UnityEngine.XR.OpenXR.OpenXRLoader", group });
            log.Add($"{group}: OpenXR loader {(ok ? "enabled" : "NOT enabled – tick it manually")}");
        }
    }

    static void EnableOpenXRFeatures(List<string> log)
    {
        var settingsType = FindType("UnityEngine.XR.OpenXR.OpenXRSettings");
        var getSettings = settingsType?.GetMethod("GetSettingsForBuildTargetGroup", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(BuildTargetGroup) }, null);
        if (getSettings == null)
        {
            log.Add("OpenXR settings API not found – enable interaction profiles manually.");
            return;
        }

        var wanted = new Dictionary<BuildTargetGroup, string[]>
        {
            [BuildTargetGroup.Standalone] = new[] { "OculusTouchControllerProfile", "MetaQuestTouchPlusControllerProfile" },
            [BuildTargetGroup.Android] = new[] { "OculusTouchControllerProfile", "MetaQuestTouchPlusControllerProfile", "MetaQuestFeature" },
        };

        foreach (var kv in wanted)
        {
            var settings = getSettings.Invoke(null, new object[] { kv.Key });
            if (settings == null) { log.Add($"{kv.Key}: no OpenXR settings yet."); continue; }
            var features = settings.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(m => m.Name == "GetFeatures" && !m.IsGenericMethodDefinition && m.GetParameters().Length == 0)
                ?.Invoke(settings, null) as Array;
            if (features == null) continue;

            var enabled = new List<string>();
            foreach (var f in features)
            {
                if (f == null || !kv.Value.Contains(f.GetType().Name)) continue;
                f.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .FirstOrDefault(p => p.Name == "enabled" && p.CanWrite && p.PropertyType == typeof(bool))
                    ?.SetValue(f, true);
                EditorUtility.SetDirty((Object)f);
                enabled.Add(f.GetType().Name);
            }
            EditorUtility.SetDirty((Object)settings);
            log.Add($"{kv.Key}: enabled {(enabled.Count > 0 ? string.Join(", ", enabled) : "no features (enable Oculus Touch profile manually)")}");
        }
    }

    // ------------------------------------------------------------------ 3. Scene

    [MenuItem("XR Course/3. Build Course Scene (Exercises 1-3)", priority = 3)]
    public static void BuildScene()
    {
        var rigPrefab = FindPrefab("XR Origin (XR Rig)");
        if (rigPrefab == null)
        {
            Notify("XR Course", "Could not find the 'XR Origin (XR Rig)' prefab. Run 'XR Course/1. Import XR Interaction Toolkit Samples' first.", "OK");
            return;
        }
        if (!Silent && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        Directory.CreateDirectory(GeneratedDir);
        Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));

        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        foreach (var cam in Object.FindObjectsByType<Camera>())
            Object.DestroyImmediate(cam.gameObject); // the XR rig brings its own camera

        // --- Exercise 1: room, rig, locomotion, grabbables
        var room = BuildRoom();
        var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
        rig.transform.SetPositionAndRotation(new Vector3(0f, 0f, -1.2f), Quaternion.identity);
        rig.AddComponent<XRSimulatorOffsetFix>();

        new GameObject("XR Interaction Manager", typeof(XRInteractionManager));
        new GameObject("EventSystem", typeof(EventSystem), typeof(XRUIInputModule));

        var sim = FindPrefab("XR Interaction Simulator") ?? FindPrefab("XR Device Simulator");
        if (sim != null) PrefabUtility.InstantiatePrefab(sim);

        BuildFurnitureAndGrabbables(room.transform);

        // --- Exercise 2: IK avatar
        var head = FindChild(rig.transform, "Main Camera");
        var left = FindChild(rig.transform, "Left Controller", "LeftHand Controller", "Left Hand");
        var right = FindChild(rig.transform, "Right Controller", "RightHand Controller", "Right Hand");
        var avatar = BuildAvatar(head, left, right, rig.transform);

        // --- Exercise 3: calculator + palm button
        var calculator = BuildCalculator(room.transform);
        BuildPalmButton(avatar, calculator);

        BuildSpectatorScreen(room.transform, avatar);

        EditorSceneManager.SaveScene(scene, ScenePath);
        AddSceneToBuild(ScenePath);
        Debug.Log($"[XR Course] Scene built and saved to {ScenePath}. head={head?.name} left={left?.name} right={right?.name} simulator={(sim != null ? sim.name : "none")}");
        Notify("XR Course", "Scene built: " + ScenePath +
            (head == null || left == null || right == null ? "\n\nWARNING: could not find camera/controllers in the rig – assign them on Avatar > AvatarIKController." : "") +
            "\n\nPress Play to test with the XR simulator.", "OK");
    }

    // ------------------------------------------------------------------ Room

    static GameObject BuildRoom()
    {
        var room = new GameObject("Room");
        var floorMat = Mat("Floor", new Color(0.55f, 0.42f, 0.30f));
        var wallMat = Mat("Wall", new Color(0.86f, 0.84f, 0.78f));
        var ceilingMat = Mat("Ceiling", new Color(0.95f, 0.95f, 0.95f));
        var frameMat = Mat("WindowFrame", new Color(0.25f, 0.2f, 0.15f));

        const float w = 6f, d = 7f, h = 3f, t = 0.1f;
        float hx = w / 2f, hz = d / 2f;

        var floor = Box("Floor", room.transform, new Vector3(0, -t / 2, 0), new Vector3(w, t, d), floorMat);
        var area = floor.AddComponent<TeleportationArea>();
        SetTeleportLayer(area);

        Box("Ceiling", room.transform, new Vector3(0, h + t / 2, 0), new Vector3(w, t, d), ceilingMat);

        // North wall (+Z) with a window, south wall solid, east/west walls – west has a second window.
        WallWithWindow("Wall North", room.transform, new Vector3(0, 0, hz + t / 2), w, h, t, 1.2f, 2.0f, 1.0f, 2.2f, Quaternion.identity, wallMat, frameMat);
        Box("Wall South", room.transform, new Vector3(0, h / 2, -hz - t / 2), new Vector3(w + 2 * t, h, t), wallMat);
        Box("Wall East", room.transform, new Vector3(hx + t / 2, h / 2, 0), new Vector3(t, h, d), wallMat);
        WallWithWindow("Wall West", room.transform, new Vector3(-hx - t / 2, 0, 0), d, h, t, 0.5f, 1.6f, 0.9f, 2.1f, Quaternion.Euler(0, 90, 0), wallMat, frameMat);

        // Ceiling light
        var lightGo = new GameObject("Room Light");
        lightGo.transform.SetParent(room.transform);
        lightGo.transform.localPosition = new Vector3(0, h - 0.2f, 0);
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Point;
        light.range = 9f;
        light.intensity = 3f;
        light.shadows = LightShadows.Soft;

        return room;
    }

    /// <summary>Builds a wall of width <paramref name="width"/> along local X with a rectangular window opening.</summary>
    static void WallWithWindow(string name, Transform parent, Vector3 basePos, float width, float height, float thick,
        float windowCenterX, float windowWidth, float sillY, float topY, Quaternion rot, Material wallMat, Material frameMat)
    {
        var wall = new GameObject(name);
        wall.transform.SetParent(parent);
        wall.transform.SetPositionAndRotation(basePos, rot);
        float half = width / 2f + thick;
        float wl = windowCenterX - windowWidth / 2f, wr = windowCenterX + windowWidth / 2f;

        Box("Left", wall.transform, new Vector3((-half + wl) / 2f, height / 2f, 0), new Vector3(wl + half, height, thick), wallMat);
        Box("Right", wall.transform, new Vector3((wr + half) / 2f, height / 2f, 0), new Vector3(half - wr, height, thick), wallMat);
        Box("Below", wall.transform, new Vector3(windowCenterX, sillY / 2f, 0), new Vector3(windowWidth, sillY, thick), wallMat);
        Box("Above", wall.transform, new Vector3(windowCenterX, (topY + height) / 2f, 0), new Vector3(windowWidth, height - topY, thick), wallMat);

        // Frame + cross bars (window is an open hole; Exercise 6 will show passthrough through it)
        const float f = 0.05f;
        Box("Sill", wall.transform, new Vector3(windowCenterX, sillY, 0), new Vector3(windowWidth + f, f, thick + 0.04f), frameMat);
        Box("Lintel", wall.transform, new Vector3(windowCenterX, topY, 0), new Vector3(windowWidth + f, f, thick + 0.04f), frameMat);
        Box("Jamb L", wall.transform, new Vector3(wl, (sillY + topY) / 2f, 0), new Vector3(f, topY - sillY, thick + 0.04f), frameMat);
        Box("Jamb R", wall.transform, new Vector3(wr, (sillY + topY) / 2f, 0), new Vector3(f, topY - sillY, thick + 0.04f), frameMat);
        Box("Mullion", wall.transform, new Vector3(windowCenterX, (sillY + topY) / 2f, 0), new Vector3(0.03f, topY - sillY, 0.03f), frameMat);
    }

    static void BuildFurnitureAndGrabbables(Transform room)
    {
        var wood = Mat("Wood", new Color(0.45f, 0.30f, 0.18f));
        var table = new GameObject("Table");
        table.transform.SetParent(room);
        table.transform.localPosition = new Vector3(0, 0, 0.4f);
        Box("Top", table.transform, new Vector3(0, 0.75f, 0), new Vector3(1.4f, 0.05f, 0.8f), wood);
        foreach (var x in new[] { -0.62f, 0.62f })
        foreach (var z in new[] { -0.32f, 0.32f })
            Box("Leg", table.transform, new Vector3(x, 0.365f, z), new Vector3(0.06f, 0.73f, 0.06f), wood);

        var shelf = new GameObject("Shelf");
        shelf.transform.SetParent(room);
        shelf.transform.localPosition = new Vector3(-2.6f, 0, -1.8f);
        Box("Shelf Top", shelf.transform, new Vector3(0, 1.0f, 0), new Vector3(0.5f, 0.04f, 1.2f), wood);
        Box("Shelf Base", shelf.transform, new Vector3(0, 0.5f, 0), new Vector3(0.5f, 1.0f, 1.2f), wood);

        var grabbables = new GameObject("Grabbables");
        grabbables.transform.SetParent(room);
        Grabbable(PrimitiveType.Cube, "Red Cube", grabbables.transform, new Vector3(-0.4f, 0.85f, 0.3f), Vector3.one * 0.12f, new Color(0.85f, 0.2f, 0.2f));
        Grabbable(PrimitiveType.Cube, "Blue Cube", grabbables.transform, new Vector3(-0.15f, 0.85f, 0.45f), Vector3.one * 0.1f, new Color(0.2f, 0.4f, 0.9f));
        Grabbable(PrimitiveType.Sphere, "Ball", grabbables.transform, new Vector3(0.2f, 0.85f, 0.35f), Vector3.one * 0.12f, new Color(0.95f, 0.8f, 0.2f));
        Grabbable(PrimitiveType.Cylinder, "Cup", grabbables.transform, new Vector3(0.45f, 0.84f, 0.5f), new Vector3(0.08f, 0.06f, 0.08f), new Color(0.3f, 0.75f, 0.4f));
        Grabbable(PrimitiveType.Capsule, "Bottle", grabbables.transform, new Vector3(-2.6f, 1.12f, -1.6f), new Vector3(0.07f, 0.1f, 0.07f), new Color(0.6f, 0.3f, 0.8f));
    }

    static void Grabbable(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Color color)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = Mat(name, color);
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 0.3f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        var grab = go.AddComponent<XRGrabInteractable>();
        grab.throwOnDetach = true;
    }

    // ------------------------------------------------------------------ Avatar

    static readonly HumanBodyBones[] AvatarBones =
    {
        HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Neck, HumanBodyBones.Head,
        HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
        HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
        HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
        HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot,
    };

    /// <summary>
    /// Builds a simple rigged robot in T-pose, generates a Humanoid animation avatar for it with
    /// AvatarBuilder, and adds an Animator + AvatarIKController. Swap in a Mixamo / Robot Kyle model
    /// later by giving it the same Animator controller and the AvatarIKController component.
    /// </summary>
    static GameObject BuildAvatar(Transform head, Transform left, Transform right, Transform rig)
    {
        var body = Mat("Avatar Body", new Color(0.25f, 0.55f, 0.85f));
        var joint = Mat("Avatar Joints", new Color(0.15f, 0.15f, 0.2f));
        var face = Mat("Avatar Face", new Color(0.95f, 0.85f, 0.7f));

        var root = new GameObject("Avatar");
        var bones = new Dictionary<HumanBodyBones, Transform>();
        Transform Bone(HumanBodyBones b, Transform parent, Vector3 local)
        {
            var t = new GameObject(b.ToString()).transform;
            t.SetParent(parent, false);
            t.localPosition = local;
            bones[b] = t;
            return t;
        }

        var hips = Bone(HumanBodyBones.Hips, root.transform, new Vector3(0, 1.0f, 0));
        var spine = Bone(HumanBodyBones.Spine, hips, new Vector3(0, 0.1f, 0));
        var chest = Bone(HumanBodyBones.Chest, spine, new Vector3(0, 0.2f, 0));
        var neck = Bone(HumanBodyBones.Neck, chest, new Vector3(0, 0.22f, 0));
        var headBone = Bone(HumanBodyBones.Head, neck, new Vector3(0, 0.1f, 0));

        foreach (var side in new[] { -1f, 1f })
        {
            bool l = side < 0;
            var shoulder = Bone(l ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder, chest, new Vector3(0.05f * side, 0.18f, 0));
            var upper = Bone(l ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm, shoulder, new Vector3(0.13f * side, 0, 0));
            var lower = Bone(l ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm, upper, new Vector3(0.28f * side, 0, 0));
            var hand = Bone(l ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand, lower, new Vector3(0.26f * side, 0, 0));
            var upLeg = Bone(l ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg, hips, new Vector3(0.1f * side, -0.05f, 0));
            var loLeg = Bone(l ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg, upLeg, new Vector3(0, -0.43f, 0));
            var foot = Bone(l ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot, loLeg, new Vector3(0, -0.42f, 0));

            Limb(upper, lower.localPosition, 0.08f, body);
            Limb(lower, hand.localPosition, 0.07f, body);
            Limb(upLeg, loLeg.localPosition, 0.11f, body);
            Limb(loLeg, foot.localPosition, 0.09f, body);
            Visual(PrimitiveType.Cube, "Hand Mesh", hand, new Vector3(0.07f * side, 0, 0), new Vector3(0.12f, 0.03f, 0.08f), joint);
            Visual(PrimitiveType.Cube, "Foot Mesh", foot, new Vector3(0, -0.05f, 0.06f), new Vector3(0.09f, 0.06f, 0.24f), joint);
            Visual(PrimitiveType.Sphere, "Shoulder Mesh", upper, Vector3.zero, Vector3.one * 0.1f, joint);
        }

        Visual(PrimitiveType.Cube, "Pelvis Mesh", hips, new Vector3(0, -0.02f, 0), new Vector3(0.3f, 0.14f, 0.18f), body);
        Visual(PrimitiveType.Cube, "Belly Mesh", spine, new Vector3(0, 0.1f, 0), new Vector3(0.28f, 0.2f, 0.16f), body);
        Visual(PrimitiveType.Cube, "Chest Mesh", chest, new Vector3(0, 0.11f, 0), new Vector3(0.38f, 0.24f, 0.2f), body);
        Limb(neck, headBone.localPosition, 0.07f, joint);
        Visual(PrimitiveType.Sphere, "Head Mesh", headBone, new Vector3(0, 0.1f, 0), new Vector3(0.2f, 0.24f, 0.22f), face);
        Visual(PrimitiveType.Cube, "Visor", headBone, new Vector3(0, 0.12f, 0.09f), new Vector3(0.16f, 0.05f, 0.06f), joint);

        // Humanoid animation avatar ("Rig > Humanoid" equivalent for a code-built skeleton)
        var desc = new HumanDescription
        {
            human = AvatarBones.Select(b => new HumanBone
            {
                boneName = bones[b].name,
                humanName = HumanTrait.BoneName[(int)b],
                limit = new HumanLimit { useDefaultValues = true }
            }).ToArray(),
            skeleton = new[] { root.transform }.Concat(bones.Values).Select(t => new SkeletonBone
            {
                name = t.name,
                position = t.localPosition,
                rotation = t.localRotation,
                scale = t.localScale
            }).ToArray(),
            upperArmTwist = 0.5f, lowerArmTwist = 0.5f, upperLegTwist = 0.5f, lowerLegTwist = 0.5f,
            armStretch = 0.05f, legStretch = 0.05f, feetSpacing = 0f, hasTranslationDoF = false
        };
        var animAvatar = AvatarBuilder.BuildHumanAvatar(root, desc);
        animAvatar.name = "RobotAvatar";
        if (!animAvatar.isValid || !animAvatar.isHuman)
            Debug.LogError("[XR Course] Generated humanoid avatar is not valid.");
        CreateOrReplace(animAvatar, GeneratedDir + "/RobotAvatar.asset");

        // Animator controller with IK Pass so OnAnimatorIK gets called
        string ctrlPath = GeneratedDir + "/AvatarIK.controller";
        AssetDatabase.DeleteAsset(ctrlPath);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ctrlPath);
        ctrl.layers[0].stateMachine.AddState("Idle");
        var layers = ctrl.layers;
        layers[0].iKPass = true;
        ctrl.layers = layers;

        var animator = root.AddComponent<Animator>();
        animator.avatar = AssetDatabase.LoadAssetAtPath<Avatar>(GeneratedDir + "/RobotAvatar.asset");
        animator.runtimeAnimatorController = ctrl;

        var ik = root.AddComponent<AvatarIKController>();
        ik.headTarget = head;
        ik.leftHandTarget = left;
        ik.rightHandTarget = right;
        ik.floorReference = rig;
        return root;
    }

    static void Limb(Transform bone, Vector3 toChild, float thickness, Material mat)
    {
        var go = Visual(PrimitiveType.Capsule, "Limb Mesh", bone, toChild / 2f, new Vector3(thickness, toChild.magnitude / 2f, thickness), mat);
        go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, toChild.normalized);
    }

    static GameObject Visual(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>()); // keep avatar meshes out of physics / rays
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    // ------------------------------------------------------------------ Calculator (Exercise 3)

    static Font UIFont => Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

    static Calculator BuildCalculator(Transform room)
    {
        var rootGo = new GameObject("Calculator");
        rootGo.transform.SetParent(room);
        // On the east wall (+X), facing into the room
        rootGo.transform.SetPositionAndRotation(new Vector3(2.93f, 1.45f, 0.3f), Quaternion.Euler(0, 90, 0));
        var calc = rootGo.AddComponent<Calculator>();

        var canvas = WorldCanvas("Calculator Canvas", rootGo.transform, new Vector2(420, 600), 0.0012f);
        calc.panel = canvas.gameObject;
        var bg = Panel("Body", canvas.transform, Vector2.zero, new Vector2(420, 600), new Color(0.12f, 0.13f, 0.16f, 0.97f));

        Panel("Screen", bg.transform, new Vector2(0, 220), new Vector2(380, 120), new Color(0.75f, 0.85f, 0.7f));
        calc.pendingDisplay = Label("Pending", bg.transform, new Vector2(0, 255), new Vector2(360, 36), 26, TextAnchor.MiddleRight, new Color(0.15f, 0.2f, 0.15f));
        calc.display = Label("Display", bg.transform, new Vector2(0, 205), new Vector2(360, 72), 60, TextAnchor.MiddleRight, new Color(0.05f, 0.08f, 0.05f));

        string[,] layout =
        {
            { "7", "8", "9", "/" },
            { "4", "5", "6", "*" },
            { "1", "2", "3", "-" },
            { "C", "0", ".", "+" },
        };
        const float cell = 92f, gap = 8f;
        float x0 = -1.5f * (cell + gap), y0 = 90f;
        for (int r = 0; r < 4; r++)
        for (int c = 0; c < 4; c++)
        {
            string key = layout[r, c];
            var pos = new Vector2(x0 + c * (cell + gap), y0 - r * (cell + gap));
            bool isOp = "+-*/".Contains(key);
            var color = isOp ? new Color(0.95f, 0.6f, 0.15f) : key == "C" ? new Color(0.8f, 0.25f, 0.25f) : new Color(0.3f, 0.32f, 0.38f);
            string label = key == "*" ? "×" : key == "/" ? "÷" : key == "-" ? "−" : key;
            var btn = UIButton("Btn " + key, bg.transform, pos, new Vector2(cell, cell), label, color);

            if (int.TryParse(key, out int digit)) UnityEventTools.AddIntPersistentListener(btn.onClick, calc.PressDigit, digit);
            else if (isOp) UnityEventTools.AddStringPersistentListener(btn.onClick, calc.PressOperator, key);
            else if (key == "C") UnityEventTools.AddPersistentListener(btn.onClick, calc.PressClear);
            else if (key == ".") UnityEventTools.AddPersistentListener(btn.onClick, calc.PressDecimal);
        }
        var eq = UIButton("Btn =", bg.transform, new Vector2(0, y0 - 4 * (cell + gap)), new Vector2(4 * cell + 3 * gap, cell * 0.8f), "=", new Color(0.2f, 0.6f, 0.35f));
        UnityEventTools.AddPersistentListener(eq.onClick, calc.PressEquals);

        return calc;
    }

    static void BuildPalmButton(GameObject avatar, Calculator calc)
    {
        var hand = avatar.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.LeftHand);
        if (hand == null) hand = FindChild(avatar.transform, "LeftHand");
        if (hand == null) { Debug.LogWarning("[XR Course] Left hand bone not found for palm button."); return; }

        // Left hand bone in T-pose: fingers point along -X, palm faces -Y.
        var anchor = new GameObject("Palm Menu Anchor").transform;
        anchor.SetParent(hand, false);
        anchor.localPosition = new Vector3(-0.07f, -0.035f, 0f);
        anchor.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.left); // canvas faces out of the palm

        var canvas = WorldCanvas("Palm Canvas", anchor, new Vector2(120, 120), 0.0008f);
        var btn = UIButton("Calculator Toggle", canvas.transform, Vector2.zero, new Vector2(110, 110), "CALC", new Color(0.95f, 0.6f, 0.15f));
        btn.GetComponentInChildren<Text>().fontSize = 30;
        UnityEventTools.AddPersistentListener(btn.onClick, calc.Toggle);
    }

    static Canvas WorldCanvas(string name, Transform parent, Vector2 size, float scale)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(TrackedDeviceGraphicRaycaster));
        go.transform.SetParent(parent, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = size;
        rt.localScale = Vector3.one * scale;
        go.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 10;
        return canvas;
    }

    static Image Panel(string name, Transform parent, Vector2 pos, Vector2 size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var img = go.GetComponent<Image>();
        img.color = color;
        return img;
    }

    static Text Label(string name, Transform parent, Vector2 pos, Vector2 size, int fontSize, TextAnchor align, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var text = go.GetComponent<Text>();
        text.font = UIFont;
        text.fontSize = fontSize;
        text.alignment = align;
        text.color = color;
        text.raycastTarget = false;
        text.text = "0";
        return text;
    }

    static Button UIButton(string name, Transform parent, Vector2 pos, Vector2 size, string label, Color color)
    {
        var img = Panel(name, parent, pos, size, color);
        var btn = img.gameObject.AddComponent<Button>();
        var colors = btn.colors;
        colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f);
        colors.pressedColor = new Color(0.7f, 0.7f, 0.7f);
        btn.colors = colors;
        var text = Label("Label", img.transform, Vector2.zero, size, 44, TextAnchor.MiddleCenter, Color.white);
        text.text = label;
        return btn;
    }

    // ------------------------------------------------------------------ Spectator screen

    static void BuildSpectatorScreen(Transform room, GameObject avatar)
    {
        var screen = GameObject.CreatePrimitive(PrimitiveType.Quad);
        screen.name = "Spectator Screen";
        Object.DestroyImmediate(screen.GetComponent<Collider>());
        screen.transform.SetParent(room);
        screen.transform.SetPositionAndRotation(new Vector3(-1.5f, 1.6f, 3.44f), Quaternion.identity);
        screen.transform.localScale = new Vector3(1.6f, 1.0f, 1f);
        var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture");
        var mat = new Material(shader) { name = "SpectatorScreen" };
        CreateOrReplace(mat, GeneratedDir + "/SpectatorScreen.mat");
        screen.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(GeneratedDir + "/SpectatorScreen.mat");

        var camGo = new GameObject("Spectator Camera");
        camGo.transform.SetParent(room);
        camGo.transform.position = new Vector3(-1.5f, 2.2f, 3.3f);
        var cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 60f;
        cam.depth = -10;
        var spectator = camGo.AddComponent<SpectatorScreen>();
        spectator.screen = screen.GetComponent<Renderer>();
        var hips = avatar.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Hips);
        spectator.lookAt = hips != null ? hips : avatar.transform;
    }

    // ------------------------------------------------------------------ Helpers

    static readonly Dictionary<string, Material> MatCache = new Dictionary<string, Material>();

    static Material Mat(string name, Color color)
    {
        string path = $"{GeneratedDir}/Materials/{name}.mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var mat = new Material(shader) { name = name };
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        mat.color = color;
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    static GameObject Box(string name, Transform parent, Vector3 localPos, Vector3 size, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        go.isStatic = true;
        return go;
    }

    static void SetTeleportLayer(TeleportationArea area)
    {
        int mask = InteractionLayerMask.GetMask("Teleport");
        if (mask != 0) area.interactionLayers = mask;
    }

    static GameObject FindPrefab(string name)
    {
        foreach (var guid in AssetDatabase.FindAssets($"\"{name}\" t:Prefab"))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (Path.GetFileNameWithoutExtension(path) == name)
                return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }
        return null;
    }

    static Transform FindChild(Transform root, params string[] names)
    {
        foreach (var n in names)
        {
            var hit = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == n);
            if (hit != null) return hit;
        }
        return null;
    }

    static void CreateOrReplace(Object asset, string path)
    {
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(asset, path);
    }

    static void AddSceneToBuild(string path)
    {
        var scenes = EditorBuildSettings.scenes.Where(s => s.path != path).ToList();
        scenes.Insert(0, new EditorBuildSettingsScene(path, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    static Type FindType(string fullName) =>
        AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(fullName, false)).FirstOrDefault(t => t != null);

    static void Invoke(object target, string method, BuildTargetGroup group, out object result)
    {
        var m = target.GetType().GetMethod(method, BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(BuildTargetGroup) }, null);
        result = m?.Invoke(target, new object[] { group });
    }
}

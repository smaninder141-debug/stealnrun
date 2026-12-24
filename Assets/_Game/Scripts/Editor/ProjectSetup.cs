using System.IO;
using StealAndRun.Match;
using StealAndRun.Net;
using StealAndRun.Player;
using Unity.AI.Navigation;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace StealAndRun.EditorTools
{
    /// <summary>
    /// Builds every generated asset from code so the project can be regenerated and reviewed (TECH §7, §8).
    /// Each step is safe to run again.
    /// </summary>
    public static class ProjectSetup
    {
        internal const string Root = "Assets/_Game";
        const string BalancePath = Root + "/Data/Balance.asset";
        const string InputPath = Root + "/Data/InputSystem_Actions.inputactions";
        const string MaterialDir = Root + "/Art/Materials";
        const string PlayerPrefabPath = Root + "/Prefabs/Player/Player.prefab";
        internal const string NetworkPrefabPath = Root + "/Prefabs/Network/NetworkManager.prefab";
        const string MatchPrefabPath = Root + "/Prefabs/Network/Match.prefab";
        internal const string BagPrefabPath = Root + "/Prefabs/Loot/LootBag.prefab";
        const string SandboxPath = Root + "/Scenes/Dev/Sandbox.unity";
        const string BootPath = Root + "/Scenes/Boot.unity";
        internal const string DefaultPrefabListPath = "Assets/DefaultNetworkPrefabs.asset";

        [MenuItem("Steal and Run/Setup/Run All", priority = 0)]
        public static void RunAll()
        {
            SetupLayers();
            ModelLibrary.Configure();
            BuildingModels.Configure();
            LookSetup.Build();
            CreateBalance();
            OutfitSetup.CreateDefs();
            VehicleSetup.CreateDefs();
            VehicleSetup.BuildPrefabs();
            BuildPlayerPrefab();
            BuildMatchPrefab();
            BuildLootBagPrefab();
            TargetSetup.BuildAll();
            FenceSetup.BuildPrefabs();
            GarageSetup.BuildPrefab();
            ShopSetup.BuildPrefabs();
            CityKit.BuildKit();
            SafehouseSetup.BuildPrefabs();
            AISetup.BuildPedestrianPrefab();
            AISetup.BuildPoliceUnitPrefab();
            BuildNetworkPrefab();
            BuildSandboxScene();
            CitySetup.BuildCityScene(); // Brightwater (GDD §10)
            BuildBootScene();
            RemoveTemplateContent();
            AssetDatabase.SaveAssets();
            Debug.Log("[Setup] Run All finished.");
        }

        // ------------------------------------------------------------------ layers

        [MenuItem("Steal and Run/Setup/Layers", priority = 20)]
        public static void SetupLayers()
        {
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tagManager.FindProperty("layers");
            foreach (var (index, name) in Layers.All)
                layers.GetArrayElementAtIndex(index).stringValue = name;
            tagManager.ApplyModifiedPropertiesWithoutUndo();

            // Triggers only care about bodies that move.
            for (int i = 0; i < 32; i++)
                Physics.IgnoreLayerCollision(Layers.Trigger, i,
                    !(i == Layers.Player || i == Layers.Vehicle || i == Layers.AI || i == Layers.Loot));

            // Loot bags never block people; they still land on the ground, walls and cars.
            Physics.IgnoreLayerCollision(Layers.Loot, Layers.Player, true);
            // Hitboxes exist for bullet raycasts only; they never touch anything.
            for (int i = 0; i < 32; i++) Physics.IgnoreLayerCollision(Layers.Hitbox, i, true);
        }

        // ------------------------------------------------------------------ data

        [MenuItem("Steal and Run/Setup/Balance Asset", priority = 21)]
        public static Balance CreateBalance()
        {
            var balance = AssetDatabase.LoadAssetAtPath<Balance>(BalancePath);
            if (balance != null) return balance;
            EnsureFolder(Path.GetDirectoryName(BalancePath));
            balance = ScriptableObject.CreateInstance<Balance>();
            AssetDatabase.CreateAsset(balance, BalancePath);
            return balance;
        }

        internal static Material Mat(string name, Color color, float smoothness = 0.1f)
        {
            string path = $"{MaterialDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                EnsureFolder(MaterialDir);
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------------------------ prefabs

        [MenuItem("Steal and Run/Setup/Player Prefab", priority = 40)]
        public static GameObject BuildPlayerPrefab()
        {
            var balance = CreateBalance();
            var f = balance.onFoot;
            var actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputPath);

            var root = new GameObject("Player") { layer = Layers.Player };
            var cc = root.AddComponent<CharacterController>();
            cc.height = f.standHeight;
            cc.radius = f.radius;
            cc.center = new Vector3(0f, f.standHeight * 0.5f, 0f);
            cc.stepOffset = 0.35f;
            cc.slopeLimit = 50f;
            cc.skinWidth = 0.04f;

            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            var outfitView = BuildBody(visual, balance);

            var tagObject = new GameObject("NameTag");
            tagObject.transform.SetParent(root.transform, false);
            tagObject.transform.localPosition = new Vector3(0f, f.standHeight + 0.35f, 0f);
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var tag = tagObject.AddComponent<TextMesh>();
            tag.font = font;
            tag.fontSize = 64;
            tag.characterSize = 0.035f;
            tag.anchor = TextAnchor.MiddleCenter;
            tag.alignment = TextAlignment.Center;
            tag.text = "Player";
            tagObject.GetComponent<MeshRenderer>().sharedMaterial = font.material;

            root.AddComponent<NetworkObject>();
            var nt = root.AddComponent<NetworkTransform>();
            nt.AuthorityMode = NetworkTransform.AuthorityModes.Owner;
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
            nt.SyncRotAngleX = nt.SyncRotAngleZ = false;
            nt.Interpolate = true;

            var input = root.AddComponent<InputReader>();
            var motor = root.AddComponent<PlayerMotor>();
            var camera = root.AddComponent<PlayerCamera>();
            var avatar = root.AddComponent<PlayerAvatar>();
            var vehicleControl = root.AddComponent<PlayerVehicleControl>();
            var hud = root.AddComponent<DevHud>();
            var health = root.AddComponent<PlayerHealth>();
            var weapons = root.AddComponent<StealAndRun.Combat.WeaponHandler>();
            var matchPlayer = root.AddComponent<MatchPlayer>();
            var carry = root.AddComponent<PlayerCarry>();
            var copTools = root.AddComponent<CopTools>();
            var interactor = root.AddComponent<PlayerInteractor>();
            var heat = root.AddComponent<StealAndRun.Heat.PlayerHeat>();

            // Greybox gun in the right hand; sized and tinted per weapon at run time.
            var gun = ModelLibrary.Place("Gun", RightHand(visual), null, HandHold, HandTurn, GunMetal(),
                Mat("Grey_Gun", new Color(0.7f, 0.7f, 0.72f), 0.4f));
            gun.SetActive(false);
            SetArray(outfitView.GetComponent<BodyAnimator>(), "held", gun);

            // What bullets hit: the full visible body. (The CharacterController's own shape is smaller
            // than its numbers by its skin width, so shots at the head would pass through.)
            var hitboxObject = new GameObject("Hitbox") { layer = Layers.Hitbox };
            hitboxObject.transform.SetParent(root.transform, false);
            var hitbox = hitboxObject.AddComponent<CapsuleCollider>();
            hitbox.isTrigger = true;
            hitbox.radius = f.radius;
            hitbox.height = f.standHeight;
            hitbox.center = new Vector3(0f, f.standHeight * 0.5f, 0f);

            Set(input, "actions", actions);
            Set(motor, "balance", balance);
            Set(motor, "input", input);
            Set(camera, "balance", balance);
            Set(camera, "input", input);
            Set(camera, "motor", motor);
            Set(avatar, "balance", balance);
            Set(avatar, "input", input);
            Set(avatar, "motor", motor);
            Set(avatar, "playerCamera", camera);
            Set(avatar, "networkTransform", nt);
            Set(avatar, "visual", visual);
            Set(avatar, "nameTag", tag);
            Set(avatar, "vehicleControl", vehicleControl);
            Set(avatar, "devHud", hud);
            Set(avatar, "body", cc);
            Set(vehicleControl, "input", input);
            Set(vehicleControl, "avatar", avatar);
            Set(hud, "avatar", avatar);
            Set(hud, "interactor", interactor);
            Set(hud, "balance", balance);
            Set(avatar, "health", health);
            Set(avatar, "weapons", weapons);
            Set(avatar, "hitbox", hitbox);
            Set(avatar, "match", matchPlayer);
            Set(avatar, "carry", carry);
            Set(avatar, "copTools", copTools);
            Set(copTools, "avatar", avatar);
            Set(copTools, "input", input);
            Set(carry, "balance", balance);
            Set(carry, "avatar", avatar);
            Set(carry, "motor", motor);
            Set(carry, "input", input);
            Set(avatar, "interactor", interactor);
            Set(interactor, "balance", balance);
            Set(interactor, "avatar", avatar);
            Set(interactor, "input", input);
            Set(avatar, "heat", heat);
            Set(heat, "balance", balance);
            Set(avatar, "outfitView", outfitView);
            Set(matchPlayer, "avatar", avatar);
            Set(matchPlayer, "outfits", OutfitSetup.CreateDefs());
            Set(health, "balance", balance);
            Set(health, "avatar", avatar);
            Set(health, "motor", motor);
            Set(health, "visual", visual);
            Set(weapons, "balance", balance);
            Set(weapons, "catalog", WeaponSetup.CreateDefs());
            Set(weapons, "avatar", avatar);
            Set(weapons, "health", health);
            Set(weapons, "motor", motor);
            Set(weapons, "playerCamera", camera);
            Set(weapons, "input", input);
            Set(weapons, "gun", gun.transform);
            Set(weapons, "gunRenderer", gun.GetComponent<Renderer>());
            Set(weapons, "tracerMaterial", Mat("Grey_Tracer", new Color(1f, 0.92f, 0.55f), 0f));

            // Local-only parts start off; PlayerAvatar turns them on for the owner.
            input.enabled = false;
            motor.enabled = false;
            camera.enabled = false;
            vehicleControl.enabled = false;
            hud.enabled = false;

            EnsureFolder(Path.GetDirectoryName(PlayerPrefabPath));
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            Object.DestroyImmediate(root);
            // As RegisterNetworkPrefab does for the others (the player prefab is not in the list): save the prefab's own
            // network id and flags, not the ones it had as a scene object.
            EditorUtility.SetDirty(prefab.GetComponent<NetworkObject>());
            AssetDatabase.SaveAssets();
            return prefab;
        }

        /// <summary>
        /// The body every person in the city has, players and pedestrians alike, under their Visual: the Person model
        /// (Tools/Blender/person.py) in rigid parts jointed at hips, knees, shoulders, elbows and neck, which <see cref="BodyAnimator"/>
        /// poses (idle, walk, run, crouch, sit, aim). One builder, so a clean robber and a pedestrian in the same outfit are the same shape
        /// (GDD §9.2). The cloth (slot 0 of the torso, arms, hips and legs) is tinted per body at run time by the
        /// <see cref="OutfitView"/> it returns, so the shared cloth material is a plain grey.
        /// </summary>
        internal static OutfitView BuildBody(Transform visual, Balance balance)
        {
            var cloth = Mat("Grey_Player", new Color(0.5f, 0.5f, 0.5f));
            var shoe = Mat("Person_Shoe", new Color(0.09f, 0.09f, 0.1f), 0.3f);
            var skin = Mat("Person_Skin", new Color(0.78f, 0.6f, 0.47f), 0.25f);
            var hair = Mat("Person_Hair", new Color(0.16f, 0.11f, 0.08f), 0.2f);
            var eye = Mat("Person_Eye", new Color(0.04f, 0.04f, 0.05f), 0.6f);

            var parts = ModelLibrary.Parts("Person");
            // Each part hangs from its parent joint: hips → torso → head and arms; hips → thighs → shins.
            GameObject Part(string name, Transform parent, params Material[] materials)
            {
                var p = parts[name];
                var go = ModelLibrary.Place(name, parent, p.mesh, Vector3.zero, Quaternion.identity, materials);
                go.transform.position = visual.TransformPoint(p.position);
                return go;
            }
            var hips = Part("Hips", visual, cloth).transform;
            var torso = Part("Torso", hips, cloth).transform;
            var head = Part("Head", torso, skin, hair, eye).transform;
            var thighL = Part("Thigh_L", hips, cloth).transform;
            var thighR = Part("Thigh_R", hips, cloth).transform;
            var shinL = Part("Shin_L", thighL, cloth, shoe).transform;
            var shinR = Part("Shin_R", thighR, cloth, shoe).transform;
            var upperL = Part("UpperArm_L", torso, cloth).transform;
            var upperR = Part("UpperArm_R", torso, cloth).transform;
            var foreL = Part("Forearm_L", upperL, cloth, skin).transform;
            var foreR = Part("Forearm_R", upperR, cloth, skin).transform;

            var view = visual.gameObject.AddComponent<OutfitView>();
            Set(view, "top", torso.GetComponent<Renderer>());
            Set(view, "legs", hips.GetComponent<Renderer>());
            SetArray(view, "topParts", upperL.GetComponent<Renderer>(), upperR.GetComponent<Renderer>(),
                foreL.GetComponent<Renderer>(), foreR.GetComponent<Renderer>());
            SetArray(view, "legParts", thighL.GetComponent<Renderer>(), thighR.GetComponent<Renderer>(),
                shinL.GetComponent<Renderer>(), shinR.GetComponent<Renderer>());

            var animator = visual.gameObject.AddComponent<BodyAnimator>();
            Set(animator, "hips", hips);
            Set(animator, "torso", torso);
            Set(animator, "head", head);
            Set(animator, "thighLeft", thighL);
            Set(animator, "thighRight", thighR);
            Set(animator, "shinLeft", shinL);
            Set(animator, "shinRight", shinR);
            Set(animator, "upperArmLeft", upperL);
            Set(animator, "upperArmRight", upperR);
            Set(animator, "forearmLeft", foreL);
            Set(animator, "forearmRight", foreR);
            return view;
        }

        /// <summary>A duffel bag (GDD §4.2): a box with physics, owned by the server.</summary>
        [MenuItem("Steal and Run/Setup/Loot Bag Prefab", priority = 43)]
        public static GameObject BuildLootBagPrefab()
        {
            var root = new GameObject("LootBag") { layer = Layers.Loot };
            // The duffel (Tools/Blender/props.py), 0.5 x 0.32 x 0.7 m on its base; the canvas is tinted per loot category.
            var visual = ModelLibrary.Place("Bag", root.transform, ModelLibrary.Mesh("Props", "LootBag"), Vector3.zero,
                Quaternion.identity, Mat("Grey_Bag", Color.white), Mat("Bag_Strap", new Color(0.08f, 0.08f, 0.09f), 0.3f));
            visual.layer = Layers.Loot;

            var box = root.AddComponent<BoxCollider>();
            box.size = new Vector3(0.5f, 0.32f, 0.7f);
            box.center = new Vector3(0f, 0.16f, 0f);
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 8f;
            rb.linearDamping = 0.2f;
            rb.angularDamping = 1.5f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            root.AddComponent<NetworkObject>();
            var nt = root.AddComponent<NetworkTransform>();
            nt.AuthorityMode = NetworkTransform.AuthorityModes.Server;
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
            nt.Interpolate = true;
            var nrb = root.AddComponent<NetworkRigidbody>();
            var bag = root.AddComponent<StealAndRun.Loot.LootBag>();
            Set(bag, "balance", CreateBalance());
            Set(bag, "networkBody", nrb);
            Set(bag, "networkTransform", nt);
            Set(bag, "body", rb);
            Set(bag, "bodyRenderer", visual.GetComponent<Renderer>());
            var recovery = root.AddComponent<StealAndRun.Loot.BagRecovery>();
            Set(recovery, "balance", CreateBalance());
            Set(recovery, "bag", bag);

            EnsureFolder(Path.GetDirectoryName(BagPrefabPath));
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, BagPrefabPath);
            Object.DestroyImmediate(root);
            RegisterNetworkPrefab(prefab);
            return prefab;
        }

        /// <summary>The session's match object: state on the server, banner and panels on each client.</summary>
        [MenuItem("Steal and Run/Setup/Match Prefab", priority = 42)]
        public static GameObject BuildMatchPrefab()
        {
            var root = new GameObject("Match");
            root.AddComponent<NetworkObject>();
            var match = root.AddComponent<MatchManager>();
            var hud = root.AddComponent<StealAndRun.UI.MatchHud>();
            var heatSystem = root.AddComponent<StealAndRun.Heat.HeatSystem>();
            root.AddComponent<StealAndRun.UI.CopMarkers>();
            root.AddComponent<StealAndRun.UI.MapScreen>();
            root.AddComponent<StealAndRun.Audio.WorldAudio>();
            var daylight = new SerializedObject(root.AddComponent<StealAndRun.UI.Daylight>());
            var presets = daylight.FindProperty("presets");
            presets.arraySize = 3;
            // Morning: low sun in the east, warm, misty; day: high, white, clear; evening: low in the west, orange,
            // dimmer, with a warm hazy sky (GDD §12, §14.14). Sky light fills the shade; the grade sets the mood.
            void Preset(int i, Vector3 angles, Color sun, float intensity, Color skyLight, Color sideLight, Color groundLight,
                Color skyTint, Color fog, Color fogSun, float fogDensity, float fogFalloff,
                float exposure, float temperature, float contrast, float saturation, float bloom)
            {
                var p = presets.GetArrayElementAtIndex(i);
                p.FindPropertyRelative("sunAngles").vector3Value = angles;
                p.FindPropertyRelative("sunColour").colorValue = sun;
                p.FindPropertyRelative("sunIntensity").floatValue = intensity;
                p.FindPropertyRelative("skyLight").colorValue = skyLight;
                p.FindPropertyRelative("sideLight").colorValue = sideLight;
                p.FindPropertyRelative("groundLight").colorValue = groundLight;
                p.FindPropertyRelative("skyTint").colorValue = skyTint;
                p.FindPropertyRelative("fogColour").colorValue = fog;
                p.FindPropertyRelative("fogSunColour").colorValue = fogSun;
                p.FindPropertyRelative("fogDensity").floatValue = fogDensity;
                p.FindPropertyRelative("fogFalloff").floatValue = fogFalloff;
                p.FindPropertyRelative("exposure").floatValue = exposure;
                p.FindPropertyRelative("temperature").floatValue = temperature;
                p.FindPropertyRelative("contrast").floatValue = contrast;
                p.FindPropertyRelative("saturation").floatValue = saturation;
                p.FindPropertyRelative("bloom").floatValue = bloom;
            }
            Preset(0, new Vector3(20f, -80f, 0f), new Color(1f, 0.86f, 0.72f), 1.6f,
                new Color(0.76f, 0.78f, 0.86f), new Color(0.64f, 0.63f, 0.64f), new Color(0.44f, 0.40f, 0.36f),
                new Color(0.55f, 0.6f, 0.7f), new Color(0.74f, 0.80f, 0.88f), new Color(1f, 0.86f, 0.68f), 0.0015f, 0.010f,
                0.35f, 8f, 0f, 8f, 0.45f);
            Preset(1, new Vector3(48f, -35f, 0f), new Color(1f, 0.96f, 0.88f), 1.7f,
                new Color(0.78f, 0.83f, 0.92f), new Color(0.66f, 0.67f, 0.70f), new Color(0.46f, 0.44f, 0.42f),
                new Color(0.42f, 0.52f, 0.68f), new Color(0.62f, 0.74f, 0.90f), new Color(0.92f, 0.92f, 0.88f), 0.0009f, 0.012f,
                0.35f, 0f, 0f, 10f, 0.35f);
            Preset(2, new Vector3(12f, 100f, 0f), new Color(1f, 0.6f, 0.38f), 1.4f,
                new Color(0.60f, 0.58f, 0.70f), new Color(0.54f, 0.48f, 0.50f), new Color(0.38f, 0.31f, 0.29f),
                new Color(0.75f, 0.45f, 0.35f), new Color(0.74f, 0.60f, 0.62f), new Color(1f, 0.66f, 0.40f), 0.0013f, 0.010f,
                0.45f, 14f, 4f, 12f, 0.55f);
            daylight.FindProperty("sky").objectReferenceValue = LookSetup.Sky;
            daylight.ApplyModifiedPropertiesWithoutUndo();
            var gameHud = root.AddComponent<StealAndRun.UI.GameHud>();
            Set(gameHud, "match", match);
            Set(match, "balance", CreateBalance());
            Set(hud, "match", match);
            Set(heatSystem, "balance", CreateBalance());

            EnsureFolder(Path.GetDirectoryName(MatchPrefabPath));
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, MatchPrefabPath);
            Object.DestroyImmediate(root);
            RegisterNetworkPrefab(prefab);
            return prefab;
        }

        [MenuItem("Steal and Run/Setup/Network Prefab", priority = 41)]
        public static GameObject BuildNetworkPrefab()
        {
            var balance = CreateBalance();
            var player = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            if (player == null) player = BuildPlayerPrefab();

            var prefabList = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(DefaultPrefabListPath);
            if (prefabList == null)
            {
                prefabList = ScriptableObject.CreateInstance<NetworkPrefabsList>();
                AssetDatabase.CreateAsset(prefabList, DefaultPrefabListPath);
            }
            if (!prefabList.Contains(player))
            {
                prefabList.Add(new NetworkPrefab { Prefab = player });
                EditorUtility.SetDirty(prefabList);
            }

            var root = new GameObject("NetworkManager");
            var manager = root.AddComponent<NetworkManager>();
            var transport = root.AddComponent<UnityTransport>();
            var connection = root.AddComponent<ConnectionManager>();
            Set(root.AddComponent<SessionService>(), "balance", CreateBalance());
            root.AddComponent<ConnectUI>();

            manager.NetworkConfig ??= new NetworkConfig();
            manager.NetworkConfig.NetworkTransport = transport;
            manager.NetworkConfig.PlayerPrefab = player;
            manager.NetworkConfig.TickRate = 30;
            manager.NetworkConfig.ConnectionApproval = true;
            manager.NetworkConfig.EnableSceneManagement = true;
            manager.NetworkConfig.Prefabs.NetworkPrefabsLists.Clear();
            manager.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(prefabList);
            Set(connection, "balance", balance);
            var matchPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MatchPrefabPath);
            if (matchPrefab == null) matchPrefab = BuildMatchPrefab();
            Set(connection, "matchPrefab", matchPrefab.GetComponent<NetworkObject>());

            EnsureFolder(Path.GetDirectoryName(NetworkPrefabPath));
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, NetworkPrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        // ------------------------------------------------------------------ scenes

        [MenuItem("Steal and Run/Setup/Sandbox Scene", priority = 60)]
        public static void BuildSandboxScene()
        {
            var networkPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(NetworkPrefabPath);
            if (networkPrefab == null) networkPrefab = BuildNetworkPrefab();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var ground = Mat("Grey_Ground", new Color(0.42f, 0.47f, 0.40f));
            var road = Mat("Grey_Road", new Color(0.40f, 0.40f, 0.42f));
            var line = Mat("Grey_Line", new Color(0.9f, 0.85f, 0.4f));
            var wallA = Mat("Grey_BuildingA", new Color(0.72f, 0.70f, 0.66f));
            var wallB = Mat("Grey_BuildingB", new Color(0.55f, 0.62f, 0.70f));
            var wallC = Mat("Grey_BuildingC", new Color(0.70f, 0.52f, 0.45f));
            var prop = Mat("Grey_Prop", new Color(0.85f, 0.75f, 0.30f));

            // Light and camera
            var lightObject = new GameObject("Sun");
            var sun = lightObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.intensity = 1.2f;
            sun.color = new Color(1f, 0.96f, 0.88f);
            lightObject.transform.rotation = Quaternion.Euler(48f, -35f, 0f);

            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = cameraObject.AddComponent<Camera>();
            cam.fieldOfView = 65f;
            cam.farClipPlane = 600f;
            cameraObject.AddComponent<AudioListener>();
            cameraObject.transform.SetPositionAndRotation(new Vector3(0f, 25f, -60f), Quaternion.Euler(25f, 0f, 0f));

            var world = new GameObject("World").transform;

            // Ground 200 x 200
            Box("Ground", world, new Vector3(0, -0.5f, 0), new Vector3(200, 1, 200), ground);

            // Road loop: 120 m square ring, 10 m wide, with a centre line. Visual only (no collider).
            var roads = new GameObject("Roads").transform;
            roads.SetParent(world, false);
            const float half = 60f, width = 10f;
            Deco("Road_N", roads, new Vector3(0, 0.01f, half), new Vector3(half * 2 + width, 0.02f, width), road);
            Deco("Road_S", roads, new Vector3(0, 0.01f, -half), new Vector3(half * 2 + width, 0.02f, width), road);
            Deco("Road_E", roads, new Vector3(half, 0.01f, 0), new Vector3(width, 0.02f, half * 2 - width), road);
            Deco("Road_W", roads, new Vector3(-half, 0.01f, 0), new Vector3(width, 0.02f, half * 2 - width), road);
            Deco("Line_N", roads, new Vector3(0, 0.025f, half), new Vector3(half * 2 - width, 0.02f, 0.2f), line);
            Deco("Line_S", roads, new Vector3(0, 0.025f, -half), new Vector3(half * 2 - width, 0.02f, 0.2f), line);
            Deco("Line_E", roads, new Vector3(half, 0.025f, 0), new Vector3(0.2f, 0.02f, half * 2 - width), line);
            Deco("Line_W", roads, new Vector3(-half, 0.025f, 0), new Vector3(0.2f, 0.02f, half * 2 - width), line);

            // Buildings of different heights, inside and outside the loop.
            var buildings = new GameObject("Buildings").transform;
            buildings.SetParent(world, false);
            (Vector3 pos, Vector3 size, Material mat)[] blocks =
            {
                (new Vector3(-30, 0, 30), new Vector3(20, 6, 16), wallA),
                (new Vector3(-5, 0, 34), new Vector3(14, 12, 12), wallB),
                (new Vector3(25, 0, 30), new Vector3(22, 24, 18), wallC),
                (new Vector3(32, 0, -8), new Vector3(16, 40, 16), wallB),
                (new Vector3(-34, 0, -30), new Vector3(18, 9, 20), wallC),
                (new Vector3(8, 0, -36), new Vector3(24, 18, 12), wallA),
                (new Vector3(-82, 0, 20), new Vector3(16, 30, 40), wallA),
                (new Vector3(82, 0, -20), new Vector3(16, 14, 50), wallC),
                (new Vector3(0, 0, 84), new Vector3(60, 8, 14), wallB),
                (new Vector3(-20, 0, -84), new Vector3(40, 20, 14), wallB),
            };
            for (int i = 0; i < blocks.Length; i++)
            {
                var b = blocks[i];
                Box($"Building_{i + 1}_{b.size.y}m", buildings, b.pos + Vector3.up * (b.size.y * 0.5f), b.size, b.mat,
                    Layers.VisionBlocker);
            }

            // Movement test course in the middle: jump heights, a walk-up ramp to a platform, a low tunnel.
            var course = new GameObject("TestCourse").transform;
            course.SetParent(world, false);
            float[] heights = { 0.5f, 1.0f, 1.2f, 1.6f, 2.2f };
            for (int i = 0; i < heights.Length; i++)
                Box($"Step_{heights[i]:0.0}m", course, new Vector3(-12 + i * 4f, heights[i] * 0.5f, -8), new Vector3(3, heights[i], 3), prop);

            Box("Platform_3m", course, new Vector3(14, 1.5f, 6), new Vector3(8, 3, 8), prop);
            var ramp = Box("Ramp_to_platform", course, Vector3.zero, new Vector3(4, 0.4f, 12.4f), prop);
            ramp.transform.SetPositionAndRotation(new Vector3(14, 1.35f, -4.0f), Quaternion.Euler(-14f, 0f, 0f));

            Box("CrouchTunnel_roof", course, new Vector3(-14, 1.55f, 8), new Vector3(6, 0.5f, 4), prop);
            Box("CrouchTunnel_wallL", course, new Vector3(-17.25f, 0.9f, 8), new Vector3(0.5f, 1.8f, 4), prop);
            Box("CrouchTunnel_wallR", course, new Vector3(-10.75f, 0.9f, 8), new Vector3(0.5f, 1.8f, 4), prop);

            // Drive-up ramp off the roads (traffic uses them), west of the loop: come down from the north and jump south.
            var jump = Box("JumpRamp", course, Vector3.zero, new Vector3(6, 0.4f, 8), prop);
            jump.transform.SetPositionAndRotation(new Vector3(-86f, 0.75f, -66f), Quaternion.Euler(0f, 90f, 12f));

            // Spawn points: eight in a ring near the centre, facing outward.
            var spawnRoot = new GameObject("SpawnPoints");
            var spawnPoints = spawnRoot.AddComponent<SpawnPoints>();
            var points = new Transform[8];
            for (int i = 0; i < points.Length; i++)
            {
                float angle = i * Mathf.PI * 2f / points.Length;
                var p = new GameObject($"Spawn_{i + 1}").transform;
                p.SetParent(spawnRoot.transform, false);
                p.position = new Vector3(Mathf.Sin(angle) * 5f, 0.05f, Mathf.Cos(angle) * 5f - 22f);
                p.rotation = Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f);
                points[i] = p;
            }
            // Team bases on opposite sides of the block (GDD §8.3): Safehouse west, Station east.
            var robberPoints = TeamBase("Safehouse", spawnRoot.transform, world, new Vector3(-46f, 0f, 0f), 90f, 5,
                Mat("Grey_Safehouse", Match.TeamColors.Robbers));
            var copPoints = TeamBase("Station", spawnRoot.transform, world, new Vector3(47f, 0f, 12f), 270f, 3,
                Mat("Grey_Station", Match.TeamColors.Cops));

            var so = new SerializedObject(spawnPoints);
            FillArray(so.FindProperty("points"), points);
            FillArray(so.FindProperty("robberPoints"), robberPoints);
            FillArray(so.FindProperty("copPoints"), copPoints);
            so.ApplyModifiedPropertiesWithoutUndo();

            // Parked cars beside the spawn ring
            VehicleSetup.AddSandboxVehicles();

            // Practice loot: four bags between the Safehouse and the middle of the block.
            AddSandboxLoot(world);

            // Robbery targets: one convenience store (GDD §4.1).
            TargetSetup.AddSandboxTargets(world);

            // Fences: pawn broker, laundromat, dock container (GDD §4.4).
            FenceSetup.AddSandboxFences(world);

            // The garage: respray and repair (GDD §8.2).
            GarageSetup.AddSandboxGarage(world);

            // The gun shop and the Station armory (GDD §8.1).
            ShopSetup.AddSandboxShops(world);

            // The Safehouse wardrobe: change clothes to clear heat (GDD §8.3).
            SafehouseSetup.AddSandboxSafehouse(world);

            // Pedestrians on sidewalks along the road loop (GDD §9.1).
            AISetup.AddSandboxPedestrians(world);

            // Traffic: a second loop south of the ring, two junctions with lights, 25 cars (GDD §9.1).
            TrafficSetup.AddSandboxTraffic(world);

            // AI police officers on foot, from the Station (GDD §9.3).
            AISetup.AddSandboxPolice();

            // Dev bootstrap
            var dev = new GameObject("DevAutoHost");
            Set(dev.AddComponent<DevAutoHost>(), "networkPrefab", networkPrefab);

            // NavMesh
            var navObject = new GameObject("NavMesh");
            var surface = navObject.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = (1 << Layers.World) | (1 << Layers.VisionBlocker);
            surface.BuildNavMesh();
            string navPath = Root + "/Scenes/Dev/Sandbox_NavMesh.asset";
            AssetDatabase.DeleteAsset(navPath);
            AssetDatabase.CreateAsset(surface.navMeshData, navPath);

            EnsureFolder(Path.GetDirectoryName(SandboxPath));
            EditorSceneManager.SaveScene(scene, SandboxPath);
            UpdateBuildSettings();
        }

        [MenuItem("Steal and Run/Setup/Boot Scene", priority = 61)]
        public static void BuildBootScene()
        {
            var networkPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(NetworkPrefabPath);
            if (networkPrefab == null) networkPrefab = BuildNetworkPrefab();

            string previous = SceneManager.GetActiveScene().path;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = cameraObject.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.09f, 0.12f);
            cameraObject.AddComponent<AudioListener>();

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(networkPrefab, scene);
            Set(instance.GetComponent<ConnectUI>(), "sceneOnHost", "City"); // Bay City (GDD §10)

            EditorSceneManager.SaveScene(scene, BootPath);
            UpdateBuildSettings();

            if (!string.IsNullOrEmpty(previous) && File.Exists(previous) && previous != BootPath)
                EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        }

        static void UpdateBuildSettings()
        {
            var list = new System.Collections.Generic.List<EditorBuildSettingsScene>();
            foreach (var path in new[] { BootPath, SandboxPath, CitySetup.ScenePath })
                if (File.Exists(path)) list.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = list.ToArray();
        }

        [MenuItem("Steal and Run/Setup/Remove Unity Template Content", priority = 80)]
        public static void RemoveTemplateContent()
        {
            foreach (var path in new[] { "Assets/TutorialInfo", "Assets/Readme.asset", "Assets/Scenes" })
            {
                if (!AssetDatabase.IsValidFolder(path) && !File.Exists(path)) continue;
                if (SceneManager.GetActiveScene().path.StartsWith(path))
                {
                    Debug.LogWarning($"[Setup] Not removing {path}: a scene inside it is open.");
                    continue;
                }
                AssetDatabase.DeleteAsset(path);
            }
        }

        // ------------------------------------------------------------------ helpers

        static void AddSandboxLoot(Transform world)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BagPrefabPath);
            if (prefab == null) prefab = BuildLootBagPrefab();
            var root = new GameObject("LootSpawner");
            var spawner = root.AddComponent<StealAndRun.Loot.LootSpawner>();
            (StealAndRun.Loot.LootCategory category, int value)[] bags =
            {
                (StealAndRun.Loot.LootCategory.Cash, 1200),
                (StealAndRun.Loot.LootCategory.Jewelry, 3500),
                (StealAndRun.Loot.LootCategory.Electronics, 800),
                (StealAndRun.Loot.LootCategory.Valuables, 2200),
            };
            var so = new SerializedObject(spawner);
            so.FindProperty("bagPrefab").objectReferenceValue = prefab;
            var entries = so.FindProperty("entries");
            entries.arraySize = bags.Length;
            for (int i = 0; i < bags.Length; i++)
            {
                var point = new GameObject("Loot_" + bags[i].category).transform;
                point.SetParent(root.transform, false);
                point.position = new Vector3(-28f + i * 2.5f, 0.3f, -12f);
                var entry = entries.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("point").objectReferenceValue = point;
                entry.FindPropertyRelative("category").enumValueIndex = (int)bags[i].category;
                entry.FindPropertyRelative("value").intValue = bags[i].value;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>A row of spawn points on a coloured pad, all facing the same way.</summary>
        internal static Transform[] TeamBase(string name, Transform spawnRoot, Transform world, Vector3 centre, float yaw, int count, Material pad)
        {
            const float spacing = 3f;
            Deco(name + "_Pad", world, centre + Vector3.up * 0.015f, new Vector3(6f, 0.02f, spacing * count + 3f), pad);
            var result = new Transform[count];
            for (int i = 0; i < count; i++)
            {
                var p = new GameObject($"{name}_Spawn_{i + 1}").transform;
                p.SetParent(spawnRoot, false);
                p.position = centre + new Vector3(0f, 0.05f, (i - (count - 1) * 0.5f) * spacing);
                p.rotation = Quaternion.Euler(0f, yaw, 0f);
                result[i] = p;
            }
            return result;
        }

        internal static void FillArray(SerializedProperty array, Transform[] items)
        {
            array.arraySize = items.Length;
            for (int i = 0; i < items.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
        }

        internal static void RegisterNetworkPrefab(GameObject prefab)
        {
            // A prefab saved from a scene object keeps the network id it had there; NGO only recomputes it
            // when the asset loads. Store the real one so the file on disk matches (and no two prefabs share one).
            var networkObject = prefab.GetComponent<NetworkObject>();
            if (networkObject != null) EditorUtility.SetDirty(networkObject);
            var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(DefaultPrefabListPath);
            if (list == null)
            {
                list = ScriptableObject.CreateInstance<NetworkPrefabsList>();
                AssetDatabase.CreateAsset(list, DefaultPrefabListPath);
            }
            if (list.Contains(prefab)) return;
            list.Add(new NetworkPrefab { Prefab = prefab });
            EditorUtility.SetDirty(list);
        }

        /// <summary>
        /// Where a drawn gun sits: in the right hand, as a child of the right forearm (so it follows every pose), its
        /// muzzle along the forearm; BodyAnimator raises that arm forward while a gun shows.
        /// </summary>
        internal static readonly Vector3 HandHold = new Vector3(0.008f, -0.36f, 0.012f);
        internal static readonly Quaternion HandTurn = Quaternion.Euler(90f, 0f, 0f);

        internal static Transform RightHand(Transform visual) => visual.Find("Hips/Torso/UpperArm_R/Forearm_R");

        /// <summary>Makes a URP Lit material alpha-blended (its colour's alpha is the opacity).</summary>
        internal static Material Transparent(Material m)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>The dark metal of every gun model (slot 0); slot 1 is the weapon's own colour.</summary>
        internal static Material GunMetal() => Mat("Gun_Metal", new Color(0.13f, 0.13f, 0.14f), 0.45f);

        internal static GameObject Primitive(PrimitiveType type, string name, Transform parent, Material material, bool keepCollider)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        /// <summary>Solid static box.</summary>
        internal static GameObject Box(string name, Transform parent, Vector3 position, Vector3 size, Material material,
            int layer = Layers.World)
        {
            var go = Primitive(PrimitiveType.Cube, name, parent, material, true);
            go.transform.position = position;
            go.transform.localScale = size;
            go.layer = layer;
            go.isStatic = true;
            return go;
        }

        /// <summary>Visual-only static box (no collider).</summary>
        internal static GameObject Deco(string name, Transform parent, Vector3 position, Vector3 size, Material material)
        {
            var go = Primitive(PrimitiveType.Cube, name, parent, material, false);
            go.transform.position = position;
            go.transform.localScale = size;
            go.isStatic = true;
            go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        internal static void Set(Object target, string property, Object value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(property);
            if (p == null) throw new System.InvalidOperationException($"{target.GetType().Name} has no serialized field '{property}'");
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void SetArray(Object target, string property, params Object[] values)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(property);
            if (p == null) throw new System.InvalidOperationException($"{target.GetType().Name} has no serialized field '{property}'");
            p.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void Set(Object target, string property, string value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(property);
            if (p == null) throw new System.InvalidOperationException($"{target.GetType().Name} has no serialized field '{property}'");
            p.stringValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void EnsureFolder(string path)
        {
            path = path.Replace('\\', '/');
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}

using StealAndRun.Combat;
using UnityEditor;
using UnityEngine;

namespace StealAndRun.EditorTools
{
    /// <summary>Creates the weapon definitions (GDD §8.1) and the catalog that orders them.</summary>
    public static class WeaponSetup
    {
        const string Dir = ProjectSetup.Root + "/Data/Weapons";
        public const string CatalogPath = Dir + "/WeaponCatalog.asset";

        struct Row
        {
            public string name; public Color tint; public Vector3 size;
            public float damage; public int pellets; public float rpm; public bool auto; public int mag; public float reload;
            public float bestMin, bestMax, max, near, far, hip, aim, recoil, recoilYaw;
            public bool vehicle, bag; public int robber, cop;
            public float stun; public StealAndRun.Match.Team onlyFor;
        }

        // Order matters: it is the slot number (keys 1–5) and the index sent over the network.
        static readonly Row[] Rows =
        {
            new Row { name = "Pistol", tint = new Color(0.75f, 0.75f, 0.78f), size = new Vector3(0.05f, 0.14f, 0.22f),
                damage = 22, pellets = 1, rpm = 300, auto = false, mag = 12, reload = 1.4f,
                bestMin = 0, bestMax = 25, max = 60, near = 1f, far = 0.4f, hip = 2f, aim = 0.4f, recoil = 1.4f, recoilYaw = 0.5f,
                vehicle = true, bag = true, robber = 0, cop = 0 },
            new Row { name = "SMG", tint = new Color(0.95f, 0.75f, 0.25f), size = new Vector3(0.06f, 0.2f, 0.42f),
                damage = 16, pellets = 1, rpm = 750, auto = true, mag = 30, reload = 2.0f,
                bestMin = 0, bestMax = 20, max = 50, near = 1f, far = 0.35f, hip = 3.5f, aim = 1.2f, recoil = 0.6f, recoilYaw = 0.5f,
                vehicle = true, bag = false, robber = 2500, cop = 2000 },
            new Row { name = "Shotgun", tint = new Color(0.85f, 0.4f, 0.25f), size = new Vector3(0.07f, 0.12f, 0.8f),
                damage = 9, pellets = 9, rpm = 70, auto = false, mag = 6, reload = 2.6f,
                bestMin = 0, bestMax = 10, max = 28, near = 1f, far = 0.2f, hip = 5f, aim = 3.5f, recoil = 4f, recoilYaw = 1f,
                vehicle = false, bag = false, robber = 3500, cop = 2500 },
            new Row { name = "Rifle", tint = new Color(0.35f, 0.8f, 0.45f), size = new Vector3(0.06f, 0.16f, 0.9f),
                damage = 30, pellets = 1, rpm = 480, auto = true, mag = 25, reload = 2.3f,
                bestMin = 15, bestMax = 60, max = 120, near = 0.75f, far = 0.6f, hip = 4f, aim = 0.25f, recoil = 0.9f, recoilYaw = 0.35f,
                vehicle = false, bag = false, robber = 6000, cop = 5000 },
            // One dart, then a long reload. No damage: it stuns so a cop can cuff without shooting.
            new Row { name = "Taser", tint = new Color(0.98f, 0.9f, 0.2f), size = new Vector3(0.06f, 0.13f, 0.18f),
                damage = 0, pellets = 1, rpm = 60, auto = false, mag = 1, reload = 3.0f,
                bestMin = 0, bestMax = 12, max = 12, near = 1f, far = 1f, hip = 1.5f, aim = 0.5f, recoil = 0.5f, recoilYaw = 0.2f,
                vehicle = false, bag = true, robber = 0, cop = 0, stun = 4f, onlyFor = StealAndRun.Match.Team.Cops },
        };

        [MenuItem("Steal and Run/Setup/Weapon Definitions", priority = 23)]
        public static WeaponCatalog CreateDefs()
        {
            ProjectSetup.EnsureFolder(Dir);
            var defs = new WeaponDef[Rows.Length];
            for (int i = 0; i < Rows.Length; i++)
            {
                var r = Rows[i];
                string path = $"{Dir}/{r.name}.asset";
                var def = AssetDatabase.LoadAssetAtPath<WeaponDef>(path);
                if (def == null) // never overwrite tuned values
                {
                    def = ScriptableObject.CreateInstance<WeaponDef>();
                    def.id = "weapon." + r.name.ToLowerInvariant();
                    def.displayName = r.name;
                    def.tint = r.tint;
                    def.modelSize = r.size;
                    def.damage = r.damage;
                    def.pellets = r.pellets;
                    def.roundsPerMinute = r.rpm;
                    def.automatic = r.auto;
                    def.magazine = r.mag;
                    def.reloadSeconds = r.reload;
                    def.bestRangeMin = r.bestMin;
                    def.bestRangeMax = r.bestMax;
                    def.maxRange = r.max;
                    def.nearMultiplier = r.near;
                    def.farMultiplier = r.far;
                    def.hipSpread = r.hip;
                    def.aimSpread = r.aim;
                    def.recoilPitch = r.recoil;
                    def.recoilYaw = r.recoilYaw;
                    def.usableFromVehicle = r.vehicle;
                    def.usableWithBag = r.bag;
                    def.robberPrice = r.robber;
                    def.copPrice = r.cop;
                    def.stunSeconds = r.stun;
                    def.onlyFor = r.onlyFor;
                    AssetDatabase.CreateAsset(def, path);
                }
                // The model is art, not a tuned value: always the current one from Props.fbx (Tools/Blender/props.py).
                def.model = ModelLibrary.Mesh("Props", r.name);
                EditorUtility.SetDirty(def);
                defs[i] = def;
            }

            var catalog = AssetDatabase.LoadAssetAtPath<WeaponCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<WeaponCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            catalog.weapons = defs;
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            return catalog;
        }
    }
}

using StealAndRun.Match;
using UnityEditor;
using UnityEngine;

namespace StealAndRun.EditorTools
{
    /// <summary>Creates the civilians' outfit pool (GDD §9.2) and the catalog that orders it.</summary>
    public static class OutfitSetup
    {
        const string Dir = ProjectSetup.Root + "/Data/Outfits";
        public const string CatalogPath = Dir + "/OutfitCatalog.asset";

        struct Row
        {
            public string name;
            public Color top, legs;
        }

        // Order matters: it is the index sent over the network. Everyday, muted colours that keep clear of the reserved
        // colours of GDD §12 in shade and in sun, tops also of the witness's phone and the loot bags, and every top well
        // apart from every other (OutfitPoolTests).
        static readonly Row[] Rows =
        {
            new Row { name = "Black Jacket", top = new Color(0.10f, 0.10f, 0.11f), legs = new Color(0.62f, 0.60f, 0.55f) },
            new Row { name = "Grey Hoodie", top = new Color(0.68f, 0.68f, 0.66f), legs = new Color(0.24f, 0.24f, 0.26f) },
            new Row { name = "Lilac Sweater", top = new Color(0.85f, 0.65f, 0.85f), legs = new Color(0.10f, 0.10f, 0.11f) },
            new Row { name = "Rose Shirt", top = new Color(0.55f, 0.35f, 0.45f), legs = new Color(0.80f, 0.72f, 0.55f) },
            new Row { name = "Leaf Windbreaker", top = new Color(0.55f, 0.70f, 0.30f), legs = new Color(0.36f, 0.36f, 0.37f) },
            new Row { name = "Jade Track Top", top = new Color(0.30f, 0.70f, 0.55f), legs = new Color(0.10f, 0.10f, 0.11f) },
            new Row { name = "Olive Field Jacket", top = new Color(0.30f, 0.35f, 0.25f), legs = new Color(0.62f, 0.60f, 0.55f) },
            new Row { name = "Pistachio Polo", top = new Color(0.75f, 0.85f, 0.65f), legs = new Color(0.10f, 0.30f, 0.25f) },
        };

        [MenuItem("Steal and Run/Setup/Outfit Definitions", priority = 24)]
        public static OutfitCatalog CreateDefs()
        {
            ProjectSetup.EnsureFolder(Dir);
            var defs = new OutfitDef[Rows.Length];
            for (int i = 0; i < Rows.Length; i++)
            {
                var r = Rows[i];
                string path = $"{Dir}/{r.name.Replace(" ", "")}.asset";
                var def = AssetDatabase.LoadAssetAtPath<OutfitDef>(path);
                if (def == null) // never overwrite tuned values
                {
                    def = ScriptableObject.CreateInstance<OutfitDef>();
                    def.id = "outfit." + r.name.ToLowerInvariant().Replace(' ', '-');
                    def.displayName = r.name;
                    def.top = r.top;
                    def.legs = r.legs;
                    AssetDatabase.CreateAsset(def, path);
                }
                defs[i] = def;
            }

            var catalog = AssetDatabase.LoadAssetAtPath<OutfitCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<OutfitCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            catalog.outfits = defs;
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            return catalog;
        }
    }
}

using UnityEngine;

namespace StealAndRun.Match
{
    /// <summary>
    /// The civilians' outfit pool (GDD §9.2) in a fixed order, shared by pedestrians and player robbers. The position in
    /// this list is what goes over the network; the string id is for saves.
    /// </summary>
    [CreateAssetMenu(menuName = "Steal and Run/Outfit Catalog", fileName = "OutfitCatalog")]
    public sealed class OutfitCatalog : ScriptableObject
    {
        public OutfitDef[] outfits = new OutfitDef[0];

        public int Count => outfits.Length;
        public OutfitDef Get(int index) => index >= 0 && index < outfits.Length ? outfits[index] : null;

        public int IndexOf(string id)
        {
            for (int i = 0; i < outfits.Length; i++)
                if (outfits[i] != null && outfits[i].id == id) return i;
            return -1;
        }

        /// <summary>The name to show for outfit <paramref name="index"/>, or a dash.</summary>
        public string NameOf(int index)
        {
            var def = Get(index);
            return def != null ? def.displayName : "—";
        }
    }
}

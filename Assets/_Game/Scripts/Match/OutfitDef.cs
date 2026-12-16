using UnityEngine;

namespace StealAndRun.Match
{
    /// <summary>
    /// One outfit from the civilians' pool (GDD §9.2): what pedestrians wear and what a clean robber passes for. Greybox:
    /// a top (the upper body and head) and trousers, each one flat colour. Mirrors the outfit table in Docs/GDD.md §9.2.
    /// </summary>
    [CreateAssetMenu(menuName = "Steal and Run/Outfit", fileName = "Outfit")]
    public sealed class OutfitDef : ScriptableObject
    {
        public string id = "outfit.grey-hoodie";
        public string displayName = "Grey Hoodie";
        [Tooltip("Shirt, jacket or jumper: the upper body and the head in the greybox.")]
        public Color top = new Color(0.68f, 0.68f, 0.66f);
        [Tooltip("Trousers.")]
        public Color legs = new Color(0.24f, 0.24f, 0.26f);

        public Look Look => new Look(top, legs);
    }
}

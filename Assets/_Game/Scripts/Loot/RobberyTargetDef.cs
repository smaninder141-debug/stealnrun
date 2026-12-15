using UnityEngine;

namespace StealAndRun.Loot
{
    /// <summary>
    /// One kind of robbery target (GDD §4.1 table). Created by "Steal and Run/Setup/Robbery Targets";
    /// the numbers here are the GDD's.
    /// </summary>
    [CreateAssetMenu(menuName = "Steal and Run/Robbery Target")]
    public sealed class RobberyTargetDef : ScriptableObject
    {
        [Tooltip("Stable id, e.g. target.convenience_store.")]
        public string id = "target.convenience_store";
        public string displayName = "Convenience store";
        [Range(1, 3)] public int tier = 1;

        [Header("Loot")]
        public int bags = 1;
        public int bagValue = 1500;
        public LootCategory category = LootCategory.Cash;

        [Header("Timings")]
        [Tooltip("Seconds of work to empty it (the register empties over this long while a gun is on the clerk).")]
        public float workSeconds = 8f;
        [Tooltip("The alarm trips this many seconds after the robbery starts, picked between min and max. 0 and 0 = on start.")]
        public float alarmDelayMin = 5f;
        public float alarmDelayMax = 12f;
        [Tooltip("Seconds after the robbery starts until the target can be robbed again. Its alarm rings until then.")]
        public float rearmSeconds = 240f;

        [Header("Holding up the clerk")]
        [Tooltip("A gun counts as on the clerk from this far (m).")]
        public float holdUpRange = 8f;
        [Tooltip("...and with the clerk within this many degrees of where you face.")]
        public float holdUpAngle = 25f;
    }
}

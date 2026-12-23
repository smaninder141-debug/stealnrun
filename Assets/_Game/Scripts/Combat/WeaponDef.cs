using StealAndRun.Match;
using UnityEngine;

namespace StealAndRun.Combat
{
    /// <summary>One weapon. Mirrors the table in Docs/GDD.md §8.1.</summary>
    [CreateAssetMenu(menuName = "Steal and Run/Weapon", fileName = "Weapon")]
    public sealed class WeaponDef : ScriptableObject
    {
        [Header("Identity")]
        public string id = "weapon.pistol";
        public string displayName = "Pistol";
        public Color tint = Color.gray;
        [Tooltip("Greybox size of the gun shown in the hand (m).")]
        public Vector3 modelSize = new Vector3(0.06f, 0.14f, 0.24f);
        [Tooltip("The gun's model (Props.fbx): slot 0 dark metal, slot 1 the tint. Without one, a box of modelSize.")]
        public Mesh model;

        [Header("Fire")]
        public float damage = 22f;
        [Min(1)] public int pellets = 1;
        public float roundsPerMinute = 300f;
        public bool automatic;
        public int magazine = 12;
        public float reloadSeconds = 1.4f;

        [Header("Range (m)")]
        public float bestRangeMin;
        public float bestRangeMax = 25f;
        public float maxRange = 60f;
        [Tooltip("Damage multiplier at point blank when closer than the best range.")]
        public float nearMultiplier = 1f;
        [Tooltip("Damage multiplier at maximum range.")]
        public float farMultiplier = 0.4f;

        [Header("Accuracy (degrees, half angle of the cone)")]
        public float hipSpread = 2.5f;
        public float aimSpread = 0.5f;
        public float recoilPitch = 1.2f;
        public float recoilYaw = 0.4f;

        [Header("Rules")]
        [Tooltip("Seconds a player hit by this is stunned (taser). 0 for ordinary guns.")]
        public float stunSeconds;
        [Tooltip("None = both teams can have it; otherwise only this team.")]
        public Team onlyFor = Team.None;
        public bool usableFromVehicle = true;
        public bool usableWithBag = true;
        public int robberPrice;
        public int copPrice;

        /// <summary>Can a player on this team carry it, and what does it cost them?</summary>
        public bool AvailableTo(Team team) => onlyFor == Team.None || onlyFor == team;
        public int PriceFor(Team team) => team == Team.Cops ? copPrice : robberPrice;

        public float FireInterval => 60f / Mathf.Max(1f, roundsPerMinute);
        public float DamageAt(float distance) =>
            damage * WeaponMath.RangeMultiplier(distance, bestRangeMin, bestRangeMax, maxRange, nearMultiplier, farMultiplier);
    }
}

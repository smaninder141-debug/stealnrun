using UnityEngine;

namespace StealAndRun.Combat
{
    /// <summary>
    /// Every weapon in the game in a fixed order. The position in this list is what goes over the
    /// network for a shot; the string id is for saves and shops.
    /// </summary>
    [CreateAssetMenu(menuName = "Steal and Run/Weapon Catalog", fileName = "WeaponCatalog")]
    public sealed class WeaponCatalog : ScriptableObject
    {
        public WeaponDef[] weapons = new WeaponDef[0];

        public int Count => weapons.Length;
        public WeaponDef Get(int index) => index >= 0 && index < weapons.Length ? weapons[index] : null;

        public int IndexOf(string id)
        {
            for (int i = 0; i < weapons.Length; i++)
                if (weapons[i] != null && weapons[i].id == id) return i;
            return -1;
        }
    }
}

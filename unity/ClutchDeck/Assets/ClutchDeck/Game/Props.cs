// Weapon and object prefabs from Resources/ClutchDeck/Weapons (Blender exports: Vanguard, Longbow, Wasp, Talon, grenades, bomb).
using System.Collections.Generic;
using ClutchDeck.Sim;
using UnityEngine;

namespace ClutchDeck.Game
{
    public static class Props
    {
        /** Rotation of a weapon under the weapon_r bone. The weapons are exported barrel-forward (+Z) with the grip at the origin;
         *  weapon_r is a child of the right hand. Tune here if the PC check shows the gun misaligned. */
        public static Quaternion WeaponGripRotation = Quaternion.identity;

        static GameObject[] all;
        static readonly Dictionary<string, GameObject> cache = new Dictionary<string, GameObject>();
        static GameObject ByKeys(params string[] keys)
        {
            var id = string.Join("|", keys);
            if (cache.TryGetValue(id, out var g)) return g;
            if (all == null) all = Resources.LoadAll<GameObject>("ClutchDeck/Weapons");
            g = null;
            foreach (var k in keys) { foreach (var p in all) if (p.name.ToLowerInvariant().Contains(k)) { g = p; break; } if (g != null) break; }
            cache[id] = g;
            return g;
        }

        public static GameObject Weapon(Weapon w) => w == Sim.Weapon.awp ? ByKeys("longbow", "sniper", "awp")
            : w == Sim.Weapon.smg ? ByKeys("wasp", "smg")
            : w == Sim.Weapon.pistol ? ByKeys("talon", "pistol")
            : ByKeys("vanguard", "rifle");
        public static GameObject Smoke => ByKeys("smoke", "fumi");
        public static GameObject Flash => ByKeys("flash");
        public static GameObject Molly => ByKeys("molotov", "molly");
        public static GameObject Bomb => ByKeys("bomb", "bombe");

        public static GameObject Spawn(GameObject prefab, Vector3 pos, Transform parent, PrimitiveType fallback, Color fallbackColor, float fallbackSize)
        {
            GameObject go;
            if (prefab != null) go = Object.Instantiate(prefab, pos, Quaternion.identity, parent);
            else
            {
                go = GameObject.CreatePrimitive(fallback);
                Object.Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(parent, false); go.transform.position = pos; go.transform.localScale = Vector3.one * fallbackSize;
                go.GetComponent<Renderer>().sharedMaterial = Look.Lit(fallbackColor, 0.4f);
            }
            return go;
        }
    }
}

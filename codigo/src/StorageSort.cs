using System;
using System.Collections.Generic;
using UnityEngine;

namespace OfflineCompanionsAI
{
    /// <summary>
    /// A qué tipo pertenece un objeto al guardarlo en un cofre: comida, mineral, madera, piedra, equipo, trofeo u
    /// otro material. Los tipos salen de los datos del juego (hornos, estaciones de cocina, recetas), así que los
    /// objetos de otros mods caen en su tipo sin listas a mano.
    /// </summary>
    internal static class StorageSort
    {
        internal const string PreparedFood = "comida_preparada";
        internal const string Ingredient = "ingrediente";
        internal const string Mead = "pocion";
        internal const string Seed = "semilla";
        internal const string Ore = "mineral";
        internal const string Fuel = "combustible";
        internal const string Wood = "madera";
        internal const string Stone = "piedra";
        internal const string Ammo = "municion";
        internal const string Gear = "equipo";
        internal const string Hide = "pieles";
        internal const string Valuables = "tesoro";
        internal const string Trophy = "trofeo";
        internal const string Other = "otro";

        private const int TierSame = 2;
        private const int TierKind = 1;

        private static HashSet<string> _foodParts;
        private static HashSet<string> _oreParts;
        private static HashSet<string> _fuelParts;

        internal static string Category(ItemDrop.ItemData item)
        {
            if (item?.m_shared == null) return Other;
            string name = item.m_dropPrefab != null ? item.m_dropPrefab.name : "";
            switch (item.m_shared.m_itemType)
            {
                case ItemDrop.ItemData.ItemType.Consumable:
                    if (Companions.CookCatalog.IsMead(name) || (item.m_shared.m_food <= 0f && item.m_shared.m_foodStamina <= 0f && item.m_shared.m_foodEitr <= 0f))
                        return Mead;
                    return Companions.CookCatalog.IsPreparedFood(item) ? PreparedFood : Ingredient;
                case ItemDrop.ItemData.ItemType.Trophy:
                    return Trophy;
                case ItemDrop.ItemData.ItemType.Ammo:
                case ItemDrop.ItemData.ItemType.AmmoNonEquipable:
                    return Ammo;
                case ItemDrop.ItemData.ItemType.Material:
                case ItemDrop.ItemData.ItemType.Misc:
                case ItemDrop.ItemData.ItemType.None:
                    break;
                default:
                    return Gear;
            }
            if (Companions.CookCatalog.IsMeadBase(name) || Companions.CookCatalog.IsMead(name)) return Mead;
            if (IsSeed(name)) return Seed;
            if (IsValuable(name)) return Valuables;
            if (IsHide(name)) return Hide;
            if (!Ready()) return Other;
            if (_oreParts.Contains(name) || IsOreName(name)) return Ore;
            if (_fuelParts.Contains(name)) return Fuel;
            if (_foodParts.Contains(name)) return Ingredient;
            if (IsWood(name)) return Wood;
            if (IsStone(name)) return Stone;
            return Other;
        }

        private static bool IsSeed(string name) =>
            !string.IsNullOrEmpty(name)
            && ((Companions.FarmController.s_seedToPlant != null && Companions.FarmController.s_seedToPlant.ContainsKey(name))
                || name.IndexOf("Seed", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Cone", StringComparison.OrdinalIgnoreCase) >= 0
                || string.Equals(name, "Acorn", StringComparison.OrdinalIgnoreCase));

        private static bool IsHide(string name) =>
            !string.IsNullOrEmpty(name)
            && (name.IndexOf("Hide", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Pelt", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Leather", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Feather", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Scale", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Jute", StringComparison.OrdinalIgnoreCase) >= 0
                || string.Equals(name, "LinenThread", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "Chitin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "Carapace", StringComparison.OrdinalIgnoreCase));

        private static bool IsValuable(string name) =>
            !string.IsNullOrEmpty(name)
            && (string.Equals(name, "Coins", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "Ruby", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "Amber", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "AmberPearl", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "SilverNecklace", StringComparison.OrdinalIgnoreCase));

        private static bool IsOreName(string name) =>
            !string.IsNullOrEmpty(name)
            && !IsHide(name)
            && (name.IndexOf("Ore", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Scrap", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Ingot", StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>Categoría dominante del cofre (>= 67% de las pilas o única categoría no-Other con >= 50%), o null si es mixto/vacío.</summary>
        internal static string DominantCategory(Inventory chest)
        {
            if (chest == null) return null;
            var counts = new Dictionary<string, int>();
            int total = 0;
            foreach (ItemDrop.ItemData stored in chest.GetAllItems())
            {
                if (stored?.m_dropPrefab == null) continue;
                total++;
                string k = Category(stored);
                counts.TryGetValue(k, out int c);
                counts[k] = c + 1;
            }
            if (total == 0) return null;
            string top = null;
            int topCount = 0;
            int otherCategorized = 0;
            foreach (KeyValuePair<string, int> kv in counts)
            {
                if (kv.Key == Other) continue;
                if (kv.Value > topCount)
                {
                    otherCategorized += topCount;
                    top = kv.Key;
                    topCount = kv.Value;
                }
                else
                {
                    otherCategorized += kv.Value;
                }
            }
            if (top == null || topCount <= 0) return null;
            if (topCount * 3 >= total * 2) return top;
            if (otherCategorized == 0 && topCount * 2 >= total) return top;
            return null;
        }

        /// <summary>True si un objeto encaja en este cofre sin estropear la organización (mismo objeto/categoría dominante, vacío o mixto).</summary>
        internal static bool Accepts(Inventory chest, ItemDrop.ItemData item)
        {
            if (chest == null || item?.m_dropPrefab == null || item.m_shared == null) return false;
            if (chest.NrOfItems() == 0) return true;
            string prefab = item.m_dropPrefab.name;
            string category = Category(item);
            string dom = DominantCategory(chest);
            if (dom != null)
            {
                // Si el cofre está claramente dedicado a una categoría (p. ej. madera), nunca acepta otra categoría aunque haya 1 objeto extraviado dentro.
                return category == dom;
            }
            if (SingleItemDedicated(chest, out string onlyPrefab))
            {
                return prefab == onlyPrefab;
            }
            return true;
        }

        private static bool SingleItemDedicated(Inventory chest, out string onlyPrefab)
        {
            onlyPrefab = null;
            foreach (ItemDrop.ItemData stored in chest.GetAllItems())
            {
                if (stored?.m_dropPrefab == null) continue;
                if (onlyPrefab == null) onlyPrefab = stored.m_dropPrefab.name;
                else if (stored.m_dropPrefab.name != onlyPrefab) return false;
            }
            return onlyPrefab != null;
        }

        private static bool IsWood(string name) =>
            name.IndexOf("Wood", StringComparison.OrdinalIgnoreCase) >= 0
            || name.IndexOf("Log", StringComparison.Ordinal) >= 0
            || name.IndexOf("Bark", StringComparison.OrdinalIgnoreCase) >= 0;

        private static bool IsStone(string name) =>
            name.IndexOf("Stone", StringComparison.OrdinalIgnoreCase) >= 0
            || name.IndexOf("Flint", StringComparison.OrdinalIgnoreCase) >= 0
            || name.IndexOf("Marble", StringComparison.OrdinalIgnoreCase) >= 0
            || name.IndexOf("Obsidian", StringComparison.OrdinalIgnoreCase) >= 0
            || name.IndexOf("Grausten", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>Junta una vez lo que entra y sale de los hornos con combustible y lo que se cocina.</summary>
        private static bool Ready()
        {
            if (_oreParts != null) return true;
            if (ZNetScene.instance == null || ObjectDB.instance == null) return false;
            var ore = new HashSet<string>();
            var fuel = new HashSet<string>();
            var food = new HashSet<string>();
            foreach (GameObject prefab in ZNetScene.instance.m_prefabs)
            {
                if (prefab == null) continue;
                Smelter smelter = prefab.GetComponent<Smelter>();
                // Solo los hornos que queman algo: el combustible (carbón) va en Fuel para no confundir cofres de madera/carbón con minerales.
                if (smelter?.m_conversion != null && smelter.m_fuelItem != null && smelter.m_maxFuel > 0)
                {
                    fuel.Add(smelter.m_fuelItem.gameObject.name);
                    foreach (Smelter.ItemConversion conversion in smelter.m_conversion)
                    {
                        if (conversion?.m_from != null) ore.Add(conversion.m_from.gameObject.name);
                        if (conversion?.m_to != null) ore.Add(conversion.m_to.gameObject.name);
                    }
                }
                CookingStation station = prefab.GetComponent<CookingStation>();
                if (station?.m_conversion != null)
                {
                    foreach (CookingStation.ItemConversion conversion in station.m_conversion)
                    {
                        if (conversion?.m_from != null) food.Add(conversion.m_from.gameObject.name);
                        if (conversion?.m_to != null) food.Add(conversion.m_to.gameObject.name);
                    }
                }
                Fermenter fermenter = prefab.GetComponent<Fermenter>();
                if (fermenter?.m_conversion != null)
                {
                    foreach (Fermenter.ItemConversion conversion in fermenter.m_conversion)
                    {
                        if (conversion?.m_from != null) food.Add(conversion.m_from.gameObject.name);
                    }
                }
            }
            foreach (Recipe recipe in ObjectDB.instance.m_recipes)
            {
                if (recipe?.m_item?.m_itemData?.m_shared == null || recipe.m_resources == null) continue;
                if (recipe.m_item.m_itemData.m_shared.m_itemType != ItemDrop.ItemData.ItemType.Consumable) continue;
                foreach (Piece.Requirement requirement in recipe.m_resources)
                {
                    if (requirement?.m_resItem != null) food.Add(requirement.m_resItem.gameObject.name);
                }
            }
            if (ore.Count == 0 && food.Count == 0) return false;
            fuel.ExceptWith(ore);
            food.ExceptWith(ore);
            food.ExceptWith(fuel);
            _oreParts = ore;
            _fuelParts = fuel;
            _foodParts = food;
            return true;
        }

        /// <summary>
        /// El cofre que mejor encaja con lo que se va a guardar: primero uno que ya tenga lo mismo, luego uno con más
        /// cosas del mismo tipo, y entre iguales el más cercano. Null si ninguno tiene nada parecido.
        /// </summary>
        internal static Container Pick(IEnumerable<Container> chests, IList<ItemDrop.ItemData> carried, Vector3 from, Func<Container, bool> fits)
        {
            if (chests == null || carried == null || carried.Count == 0) return null;
            var wanted = new List<KeyValuePair<string, string>>();
            foreach (ItemDrop.ItemData item in carried)
            {
                if (item?.m_dropPrefab == null || item.m_shared == null) continue;
                wanted.Add(new KeyValuePair<string, string>(item.m_dropPrefab.name, Category(item)));
            }
            if (wanted.Count == 0) return null;

            Container best = null;
            int bestTier = 0, bestAmount = 0;
            float bestDistance = float.MaxValue;
            foreach (Container chest in chests)
            {
                Inventory inventory = chest != null ? chest.GetInventory() : null;
                if (inventory == null || !fits(chest)) continue;
                int tier = Score(inventory, wanted, out int amount);
                if (tier == 0) continue;
                float distance = Vector3.Distance(from, chest.transform.position);
                bool better = tier > bestTier
                    || tier == bestTier && amount > bestAmount
                    || tier == bestTier && amount == bestAmount && distance < bestDistance;
                if (!better) continue;
                best = chest;
                bestTier = tier;
                bestAmount = amount;
                bestDistance = distance;
            }
            return best;
        }

        /// <summary>
        /// Como Pick, pero si ningún cofre tiene nada parecido usa uno vacío y, si no hay, uno mixto. Nunca uno
        /// dedicado a otra cosa (solo madera, solo un mismo objeto...). Null si no queda ninguno así.
        /// </summary>
        internal static Container Choose(IEnumerable<Container> chests, IList<ItemDrop.ItemData> carried, Vector3 from, Func<Container, bool> fits)
        {
            Container pick = Pick(chests, carried, from, fits);
            if (pick != null || chests == null) return pick;
            Container empty = null, mixed = null;
            float emptyDistance = float.MaxValue, mixedDistance = float.MaxValue;
            foreach (Container chest in chests)
            {
                Inventory inventory = chest != null ? chest.GetInventory() : null;
                if (inventory == null || !fits(chest)) continue;
                float distance = Vector3.Distance(from, chest.transform.position);
                if (inventory.NrOfItems() == 0)
                {
                    if (distance < emptyDistance) { empty = chest; emptyDistance = distance; }
                }
                else if (!Dedicated(inventory) && distance < mixedDistance)
                {
                    mixed = chest;
                    mixedDistance = distance;
                }
            }
            return empty ?? mixed;
        }

        /// <summary>Un cofre con una categoría dominante (toda o casi toda madera, mineral...) o un solo objeto.</summary>
        internal static bool Dedicated(Inventory chest)
        {
            return DominantCategory(chest) != null || SingleItemDedicated(chest, out _);
        }

        private static int Score(Inventory chest, List<KeyValuePair<string, string>> wanted, out int amount)
        {
            string dom = DominantCategory(chest);
            var byName = new Dictionary<string, int>();
            var byKind = new Dictionary<string, int>();
            foreach (ItemDrop.ItemData stored in chest.GetAllItems())
            {
                if (stored?.m_dropPrefab == null) continue;
                string name = stored.m_dropPrefab.name;
                byName.TryGetValue(name, out int count);
                byName[name] = count + stored.m_stack;
                string kind = Category(stored);
                byKind.TryGetValue(kind, out count);
                byKind[kind] = count + stored.m_stack;
            }
            int tier = 0;
            amount = 0;
            var counted = new HashSet<string>();
            foreach (KeyValuePair<string, string> item in wanted)
            {
                if (dom != null && item.Value != dom) continue;
                int itemTier = 0, itemAmount = 0;
                if (byName.TryGetValue(item.Key, out int same))
                {
                    itemTier = TierSame;
                    itemAmount = same;
                }
                // "Otro material" no es un tipo: dos cosas sin tipo no tienen por qué ir juntas.
                else if (item.Value != Other && byKind.TryGetValue(item.Value, out int kind))
                {
                    itemTier = TierKind;
                    itemAmount = kind;
                }
                if (itemTier > tier)
                {
                    tier = itemTier;
                    amount = 0;
                    counted.Clear();
                }
                if (itemTier == tier && itemTier > 0 && counted.Add(itemTier == TierSame ? item.Key : item.Value))
                {
                    amount += itemAmount;
                }
            }
            return tier;
        }
    }
}

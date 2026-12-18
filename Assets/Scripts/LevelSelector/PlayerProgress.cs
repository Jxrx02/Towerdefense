using System;
using System.Collections.Generic;
using LevelSelector.Definitions;
using TowerDefense;
using TowerDefense.Research;
using UnityEngine;

namespace LevelSelector
{
    /// <summary>
    /// Laufzeit-Zustand der Spielerprogression.
    ///
    ///   XP / Heldenlevel   gespeichert im LevelProgressManager (playerXp)
    ///   Verfügbarkeit      Heldenstufe (PlayerProgressionDefinition.levels) UND alle Voraussetzungen (nodeSettings.requires)
    ///   Besitz             gekauft mit Forschungspunkten (Waffen: ownedWeapons, Perks/Mutatoren: ownedContent), Preis 0 = kostenlos
    ///   Ausrüstung         bleibt im LevelLoadoutManager (CurrentLoadout), hier wird nur gelesen
    ///
    /// Zustand eines Inhalts: Locked (Stufe oder Voraussetzung fehlt), Purchasable (verfügbar, noch nicht gekauft), Owned.
    /// Eine eigene Verwaltung für das Loadout gibt es nicht.
    /// </summary>
    public static class PlayerProgress
    {
        public struct LevelState
        {
            public int level;          // 1-basiert
            public int xpIntoLevel;    // XP innerhalb der aktuellen Stufe
            public int xpForNext;      // XP bis zur nächsten Stufe (0 bei Max)
            public bool isMax;

            public float Fraction => isMax ? 1f : (xpForNext > 0 ? Mathf.Clamp01((float)xpIntoLevel / xpForNext) : 1f);
        }

        public struct Requirement
        {
            public string text;
            public bool met;
        }

        private static PlayerProgressionDefinition _definition;
        private static ProgressionTree _tree;
        private static bool _loaded;

        /// <summary>XP, Besitz oder Forschungspunkte haben sich geändert. UIs aktualisieren sich daraufhin.</summary>
        public static event Action Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()   // nötig, falls "Domain Reload" aus ist
        {
            _definition = null;
            _tree = null;
            _loaded = false;
            Changed = null;
        }

        public static PlayerProgressionDefinition Definition
        {
            get
            {
                if (!_loaded)
                {
                    _definition = Resources.Load<PlayerProgressionDefinition>("PlayerProgression");
                    _loaded = true;
                    Debug.Log("PlayerProgressionDefinition geladen: " + (_definition != null ? _definition.name : "NICHT GEFUNDEN"));
                }

                return _definition;
            }
        }

        /// <summary>Baum aus der Definition (einmal gebaut). Die Struktur ändert sich zur Laufzeit nicht.</summary>
        public static ProgressionTree Tree => _tree ??= ProgressionTree.Build(Definition);

        public static bool HasProgression =>
            Definition != null && Definition.levels != null && Definition.levels.Count > 0;

        // ── XP / Level ────────────────────────────────────────────

        public static int TotalXp => LevelProgressManager.GetPlayerXp();

        public static void AddXp(int amount)
        {
            LevelProgressManager.AddPlayerXp(amount);
            Changed?.Invoke();
        }

        public static LevelState Evaluate(int totalXp)
        {
            PlayerProgressionDefinition def = Definition;

            if (def == null || def.levels == null || def.levels.Count == 0)
                return new LevelState { level = 1, isMax = true };

            int remaining = Mathf.Max(0, totalXp);
            int level = 1;

            // levels[i] = Stufe i+1. levels[level].xpRequired = Kosten für Stufe level+1
            while (level < def.levels.Count)
            {
                int need = Mathf.Max(1, def.levels[level].xpRequired);

                if (remaining < need)
                    return new LevelState { level = level, xpIntoLevel = remaining, xpForNext = need };

                remaining -= need;
                level++;
            }

            return new LevelState { level = level, isMax = true };
        }

        public static int CurrentLevel => Evaluate(TotalXp).level;

        /// <summary>Zum Testen: XP zurücksetzen. Käufe bleiben erhalten.</summary>
        public static void ResetXp()
        {
            LevelProgressManager.ResetPlayerXp();
            Changed?.Invoke();
        }

        // ── Stufe, Preis, Voraussetzungen ─────────────────────────

        /// <summary>Stufe, ab der der Inhalt verfügbar ist. 0 = steht in keiner Stufe (von Beginn an).</summary>
        public static int GetUnlockLevel(PerkDefinition perk) => FindUnlockLevel(perk);
        public static int GetUnlockLevel(MutatorDefinition mutator) => FindUnlockLevel(mutator);
        public static int GetUnlockLevel(WeaponDefinition weapon) => FindUnlockLevel(weapon);

        private static int FindUnlockLevel(UnityEngine.Object content)
        {
            return Definition != null && content != null ? Definition.GetUnlockLevel(content) : 0;
        }

        /// <summary>Preis in Forschungspunkten: nodeSettings, sonst WeaponDefinition.purchaseCost bzw. Standardpreis. 0 = kostenlos.</summary>
        public static int GetCost(UnityEngine.Object content)
        {
            ProgressionNodeSettings settings = Definition != null ? Definition.GetSettings(content) : null;

            if (settings != null && settings.researchCost >= 0)
                return settings.researchCost;

            switch (content)
            {
                case WeaponDefinition weapon: return Mathf.Max(0, weapon.purchaseCost);
                case MutatorDefinition _: return Definition != null ? Definition.defaultMutatorCost : 0;
                case PerkDefinition _: return Definition != null ? Definition.defaultPerkCost : 0;
                default: return 0;
            }
        }

        public static string KeyOf(UnityEngine.Object content)
        {
            if (content is WeaponDefinition) return "Weapon:" + content.name;
            if (content is MutatorDefinition) return "Mutator:" + content.name;
            return "Perk:" + content.name;
        }

        private static bool IsPurchased(UnityEngine.Object content)
        {
            return content is WeaponDefinition weapon
                ? LevelProgressManager.IsWeaponPurchased(weapon.name)
                : LevelProgressManager.IsContentPurchased(KeyOf(content));
        }

        // ── Zustand ───────────────────────────────────────────────

        public static UnlockState GetState(UnityEngine.Object content) => StateOf(content, CurrentLevel, 0);

        public static UnlockState GetState(ProgressionUnlock unlock) => GetState(unlock.definition);

        private static UnlockState StateOf(UnityEngine.Object content, int heroLevel, int depth)
        {
            if (content == null || depth > 24)   // Tiefe schützt vor Zyklen in den Voraussetzungen
                return UnlockState.Locked;

            if (heroLevel < FindUnlockLevel(content))
                return UnlockState.Locked;

            ProgressionNodeSettings settings = Definition != null ? Definition.GetSettings(content) : null;

            if (settings != null && settings.requires != null)
            {
                foreach (ScriptableObject requirement in settings.requires)
                    if (requirement != null && StateOf(requirement, heroLevel, depth + 1) != UnlockState.Owned)
                        return UnlockState.Locked;
            }

            return GetCost(content) <= 0 || IsPurchased(content) ? UnlockState.Owned : UnlockState.Purchasable;
        }

        /// <summary>Perk/Mutator/Waffe ist verfügbar (Stufe und Voraussetzungen erfüllt).</summary>
        public static bool IsPerkAvailable(PerkDefinition perk) => GetState(perk) != UnlockState.Locked;
        public static bool IsMutatorAvailable(MutatorDefinition mutator) => GetState(mutator) != UnlockState.Locked;
        public static bool IsWeaponUnlocked(WeaponDefinition weapon) => GetState(weapon) != UnlockState.Locked;

        /// <summary>Im Besitz und damit im Loadout nutzbar.</summary>
        public static bool IsPerkUnlocked(PerkDefinition perk) => GetState(perk) == UnlockState.Owned;
        public static bool IsMutatorUnlocked(MutatorDefinition mutator) => GetState(mutator) == UnlockState.Owned;
        public static bool IsWeaponOwned(WeaponDefinition weapon) => GetState(weapon) == UnlockState.Owned;
        public static UnlockState GetWeaponState(WeaponDefinition weapon) => GetState(weapon);

        /// <summary>Fehlende und erfüllte Voraussetzungen für die Detailansicht.</summary>
        public static List<Requirement> GetRequirements(UnityEngine.Object content)
        {
            var list = new List<Requirement>();
            if (content == null) return list;

            int level = FindUnlockLevel(content);
            if (level > 1)
                list.Add(new Requirement { text = Texts.Tree.NeedsLevel(level), met = CurrentLevel >= level });

            ProgressionNodeSettings settings = Definition != null ? Definition.GetSettings(content) : null;

            if (settings != null && settings.requires != null)
            {
                foreach (ScriptableObject requirement in settings.requires)
                {
                    if (requirement == null) continue;

                    list.Add(new Requirement
                    {
                        text = Texts.Tree.NeedsUnlock(Describe(requirement).name),
                        met = GetState(requirement) == UnlockState.Owned
                    });
                }
            }

            return list;
        }

        /// <summary>Kurzer Hinweis auf Kachel oder Badge ("LV 3", "5 RP").</summary>
        public static string GetBadge(UnityEngine.Object content)
        {
            switch (GetState(content))
            {
                case UnlockState.Purchasable:
                    return Texts.Research.Cost(GetCost(content));

                case UnlockState.Locked:
                    int level = FindUnlockLevel(content);
                    return level > CurrentLevel ? Texts.Progression.LevelBadge(level) : Texts.Common.Locked.ToUpperInvariant();

                default:
                    return "";
            }
        }

        /// <summary>Warum ein Inhalt noch nicht nutzbar ist (erste offene Voraussetzung).</summary>
        public static string DescribeLock(UnityEngine.Object content)
        {
            UnlockState state = GetState(content);

            if (state == UnlockState.Purchasable)
                return Texts.Tree.BuyInMenu;

            foreach (Requirement requirement in GetRequirements(content))
                if (!requirement.met) return requirement.text;

            return "";
        }

        // ── Kauf ──────────────────────────────────────────────────

        /// <summary>Forschungspunkte, mit denen Inhalte bezahlt werden (dasselbe Konto wie die Forschung).</summary>
        public static int PointsBalance =>
            ResearchManager.Instance != null ? ResearchManager.Instance.researchPoints : 0;

        public static bool CanAffordWeapon(WeaponDefinition weapon) =>
            weapon != null && PointsBalance >= GetCost(weapon);

        public static PurchaseResult TryPurchaseWeapon(WeaponDefinition weapon) => TryPurchase(weapon);

        /// <summary>
        /// Kauft einen verfügbaren Inhalt. Der Besitz wird zuerst gespeichert, dann werden die Punkte abgezogen,
        /// damit bei einem Abbruch dazwischen nie bezahlt wird, ohne den Inhalt zu besitzen.
        /// </summary>
        public static PurchaseResult TryPurchase(UnityEngine.Object content)
        {
            if (content == null) return PurchaseResult.Unavailable;

            UnlockState state = GetState(content);
            if (state == UnlockState.Locked) return PurchaseResult.Locked;
            if (state == UnlockState.Owned) return PurchaseResult.AlreadyOwned;

            ResearchManager research = ResearchManager.Instance;
            if (research == null || LevelProgressManager.Instance == null) return PurchaseResult.Unavailable;

            int cost = GetCost(content);
            if (!research.CanAffordResearch(cost)) return PurchaseResult.NotEnoughPoints;

            if (content is WeaponDefinition weapon)
                LevelProgressManager.MarkWeaponPurchased(weapon.name);
            else
                LevelProgressManager.MarkContentPurchased(KeyOf(content));

            research.SpendResearchPoints(cost);

            Changed?.Invoke();
            return PurchaseResult.Success;
        }

        // ── NEW ───────────────────────────────────────────────────

        /// <summary>Verfügbar, aber vom Spieler noch nicht angesehen.</summary>
        public static bool IsNew(UnityEngine.Object content)
        {
            return GetState(content) != UnlockState.Locked && !LevelProgressManager.IsUnlockSeen(KeyOf(content));
        }

        public static void MarkSeen(UnityEngine.Object content)
        {
            LevelProgressManager.MarkUnlockSeen(KeyOf(content));
        }

        /// <summary>
        /// Einmalig pro Savegame: alles, was schon verfügbar ist, gilt als gesehen. Sonst wäre beim ersten Start
        /// mit dem neuen System alles "NEW".
        /// </summary>
        public static void EnsureSeenInitialized()
        {
            if (!HasProgression || LevelProgressManager.Instance == null || LevelProgressManager.SeenInitialized)
                return;

            foreach (ProgressionNode node in Tree.nodes)
                if (GetState(node.Content) != UnlockState.Locked)
                    LevelProgressManager.MarkUnlockSeen(KeyOf(node.Content), false);

            LevelProgressManager.FinishSeenInitialization();
        }

        // ── Ausrüstung (Quelle: Loadout) ──────────────────────────

        /// <summary>
        /// Waffe ausgerüstet bzw. Perk/Mutator aktiv. Maßgeblich ist das aktuelle Loadout des LevelLoadoutManager.
        /// Gibt es keins, wird das zuletzt gespeicherte Loadout des zuletzt gespielten Levels gelesen.
        /// </summary>
        public static bool IsEquipped(UnityEngine.Object content)
        {
            LevelLoadout loadout = LevelLoadoutManager.Instance != null ? LevelLoadoutManager.Instance.CurrentLoadout : null;

            if (loadout != null)
            {
                switch (content)
                {
                    case WeaponDefinition weapon: return loadout.weapon == weapon;
                    case PerkDefinition perk: return loadout.HasPerk(perk);
                    case MutatorDefinition mutator: return loadout.HasMutator(mutator);
                    default: return false;
                }
            }

            return LoadoutMemory.Contains(OverworldSession.LastLevelIndex, content);
        }

        // ── Beschreibung für die UI ───────────────────────────────

        public static ProgressionUnlock Describe(UnityEngine.Object content)
        {
            switch (content)
            {
                case PerkDefinition perk: return Describe(perk);
                case MutatorDefinition mutator: return Describe(mutator);
                case WeaponDefinition weapon: return Describe(weapon);
                default: return default;
            }
        }

        public static ProgressionUnlock Describe(PerkDefinition perk) =>
            new ProgressionUnlock(UnlockKind.Perk, perk, perk.perkName, perk.description, perk.icon,
                FindUnlockLevel(perk), perk.ScoreMultiplier, GetCost(perk));

        public static ProgressionUnlock Describe(MutatorDefinition mutator) =>
            new ProgressionUnlock(UnlockKind.Mutator, mutator, mutator.mutatorName, mutator.description, mutator.icon,
                FindUnlockLevel(mutator), mutator.ScoreMultiplier, GetCost(mutator));

        public static ProgressionUnlock Describe(WeaponDefinition weapon) =>
            new ProgressionUnlock(UnlockKind.Weapon, weapon, weapon.weaponName,
                Texts.Progression.WeaponDescription(weapon.passiveDescription, weapon.activeDescription), weapon.icon,
                FindUnlockLevel(weapon), 1f, GetCost(weapon));

        /// <summary>Alles, was mit genau dieser Stufe verfügbar wird (Perk, Mutatoren, Waffen).</summary>
        public static List<ProgressionUnlock> GetUnlocksAtLevel(int level)
        {
            var result = new List<ProgressionUnlock>();
            PlayerProgressionDefinition def = Definition;

            if (def == null || level < 1 || level > def.levels.Count)
                return result;

            ProgressionLevel entry = def.levels[level - 1];

            if (entry.unlockPerk != null)
                result.Add(Describe(entry.unlockPerk));

            if (entry.unlockMutators != null)
                foreach (MutatorDefinition mutator in entry.unlockMutators)
                    if (mutator != null) result.Add(Describe(mutator));

            if (entry.unlockWeapons != null)
                foreach (WeaponDefinition weapon in entry.unlockWeapons)
                    if (weapon != null) result.Add(Describe(weapon));

            return result;
        }

        /// <summary>Nächster Inhalt oberhalb der aktuellen Stufe.</summary>
        public static bool GetNextUnlock(int currentLevel, out ProgressionUnlock unlock)
        {
            unlock = default;

            PlayerProgressionDefinition def = Definition;
            if (def == null) return false;

            for (int level = currentLevel + 1; level <= def.levels.Count; level++)
            {
                List<ProgressionUnlock> unlocks = GetUnlocksAtLevel(level);

                if (unlocks.Count > 0)
                {
                    unlock = unlocks[0];
                    return true;
                }
            }

            return false;
        }
    }
}
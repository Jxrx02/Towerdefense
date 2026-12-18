using System;
using System.Collections.Generic;
using System.IO;
using LevelSelector.Definitions;
using TowerDefense.Research;
using UnityEngine;

namespace LevelSelector
{
    /// <summary>Format des zuletzt gespielten Loadouts ("Waffe;Perk,Perk;Mutator"). Schreiben macht LevelLoadoutUI.</summary>
    public static class LoadoutMemory
    {
        public static string Key(int levelIndex) => "last_loadout_" + levelIndex;

        /// <summary>Stand das Asset im zuletzt gespeicherten Loadout dieses Levels? (Fallback für die Anzeige im Hauptmenü)</summary>
        public static bool Contains(int levelIndex, UnityEngine.Object content)
        {
            if (content == null) return false;

            string[] parts = PlayerPrefs.GetString(Key(levelIndex), "").Split(';');
            if (parts.Length != 3) return false;

            int index = content is WeaponDefinition ? 0 : content is PerkDefinition ? 1 : 2;

            foreach (string name in parts[index].Split(','))
                if (name == content.name) return true;

            return false;
        }
    }

    [Serializable]
    public class LevelProgress
    {
        public int levelIndex;
        public int highscore;
        public bool completed;
        public List<string> completedQuests = new();
    }

    [Serializable]
    public class LevelProgressSaveData
    {
        public int unlockedLevel = 1;

        // Spieler-XP für das Level-System. Alte Savegames laden mit 0.
        public int playerXp;

        // Gekaufte Waffen (Asset-Name). Alte Savegames laden mit leerer Liste.
        public List<string> ownedWeapons = new();

        // Gekaufte Perks und Mutatoren ("Perk:Name", "Mutator:Name")
        public List<string> ownedContent = new();

        // Freischaltungen, die der Spieler schon gesehen hat (Basis für das NEW-Kennzeichen)
        public List<string> seenUnlocks = new();
        public bool seenInitialized;

        // Heldenstufe, die zuletzt im Progression-Panel gezeigt wurde (Level-Up-Animation)
        public int seenProgressionLevel;

        public List<LevelProgress> levels = new();
    }

    public class LevelProgressManager : MonoBehaviour
    {
        public static LevelProgressManager Instance { get; private set; }

        private LevelProgressSaveData data;

        private string savePath;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            savePath = Path.Combine(
                Application.persistentDataPath,
                "levelProgress.json");

            Load();
        }

        public static int GetUnlockedLevel()
        {
            if (Instance == null)
                return 1;

            return Instance.data.unlockedLevel;
        }

        // ── Spieler-XP ────────────────────────────────────────────

        public static int GetPlayerXp()
        {
            return Instance != null ? Instance.data.playerXp : 0;
        }

        public static void AddPlayerXp(int amount)
        {
            if (Instance == null)
            {
                Debug.LogWarning("LevelProgressManager.AddPlayerXp: Kein LevelProgressManager vorhanden, XP wurden nicht gespeichert.");
                return;
            }

            Instance.data.playerXp = Mathf.Max(0, Instance.data.playerXp + amount);
            Instance.Save();
        }

        /// <summary>Zum Testen: Spieler-XP zurücksetzen.</summary>
        public static void ResetPlayerXp()
        {
            if (Instance == null) return;

            Instance.data.playerXp = 0;
            Instance.Save();
        }

        // ── Gekaufte Waffen ───────────────────────────────────────

        public static bool IsWeaponPurchased(string weaponId)
        {
            return Instance != null &&
                   Instance.data.ownedWeapons != null &&
                   Instance.data.ownedWeapons.Contains(weaponId);
        }

        public static void MarkWeaponPurchased(string weaponId)
        {
            if (Instance == null)
            {
                Debug.LogWarning("LevelProgressManager.MarkWeaponPurchased: Kein LevelProgressManager vorhanden, Kauf wurde nicht gespeichert.");
                return;
            }

            if (Instance.data.ownedWeapons == null)
                Instance.data.ownedWeapons = new List<string>();

            if (!Instance.data.ownedWeapons.Contains(weaponId))
            {
                Instance.data.ownedWeapons.Add(weaponId);
                Instance.Save();
            }
        }

        // ── Gekaufte Perks / Mutatoren ────────────────────────────

        public static bool IsContentPurchased(string key)
        {
            return Instance != null &&
                   Instance.data.ownedContent != null &&
                   Instance.data.ownedContent.Contains(key);
        }

        public static void MarkContentPurchased(string key)
        {
            if (Instance == null)
            {
                Debug.LogWarning("LevelProgressManager.MarkContentPurchased: Kein LevelProgressManager vorhanden, Kauf wurde nicht gespeichert.");
                return;
            }

            if (Instance.data.ownedContent == null)
                Instance.data.ownedContent = new List<string>();

            if (!Instance.data.ownedContent.Contains(key))
            {
                Instance.data.ownedContent.Add(key);
                Instance.Save();
            }
        }

        // ── NEW-Kennzeichen und Level-Up-Anzeige ──────────────────

        public static bool SeenInitialized => Instance != null && Instance.data.seenInitialized;

        public static bool IsUnlockSeen(string key)
        {
            return Instance == null ||
                   (Instance.data.seenUnlocks != null && Instance.data.seenUnlocks.Contains(key));
        }

        public static void MarkUnlockSeen(string key, bool save = true)
        {
            if (Instance == null) return;

            if (Instance.data.seenUnlocks == null)
                Instance.data.seenUnlocks = new List<string>();

            if (Instance.data.seenUnlocks.Contains(key)) return;

            Instance.data.seenUnlocks.Add(key);
            if (save) Instance.Save();
        }

        public static void FinishSeenInitialization()
        {
            if (Instance == null) return;

            Instance.data.seenInitialized = true;
            Instance.Save();
        }

        public static int SeenProgressionLevel
        {
            get => Instance != null ? Instance.data.seenProgressionLevel : 0;
            set
            {
                if (Instance == null || Instance.data.seenProgressionLevel == value) return;

                Instance.data.seenProgressionLevel = value;
                Instance.Save();
            }
        }

        // ── Level ─────────────────────────────────────────────────

        public int GetHighscore(int levelIndex)
        {
            var level = GetLevel(levelIndex);

            return level != null
                ? level.highscore
                : 0;
        }

        /// <summary>
        /// Speichert das Ergebnis und schreibt die Forschungspunkte gut. Einmal pro Levelabschluss aufrufen
        /// (LevelManager.FinishLevel ist dagegen abgesichert). Belohnung:
        ///   Erstabschluss      Basispunkte (ResearchManager), Faktor und Bonus aus der LevelDefinition, Score-Bonus
        ///   Wiederholung       nur, wenn LevelDefinition.repeatableReward gesetzt ist
        ///   neue Quests        je Quest einmalig (LevelQuestDefinition.researchPoints oder der globale Wert)
        /// </summary>
        public ResearchReward CompleteLevel(
            LevelResult result,
            LevelDefinition definition)
        {
            if (!result.victory)
                return default;

            var progress = GetOrCreateLevel(result.levelIndex);

            bool firstClear = !progress.completed;
            progress.completed = true;

            if (result.score > progress.highscore)
            {
                progress.highscore = result.score;
            }

            if (result.levelIndex + 1 > data.unlockedLevel)
            {
                data.unlockedLevel = result.levelIndex + 1;
            }

            ResearchManager research = ResearchManager.Instance;
            int questPoints = 0;

            foreach (var quest in definition.quests)
            {
                if (quest == null)
                    continue;

                if (quest.IsCompleted(
                        LevelLoadoutManager.Instance.CurrentLoadout,
                        result))
                {
                    if (!progress.completedQuests
                        .Contains(quest.name))
                    {
                        progress.completedQuests.Add(quest.name);

                        if (research != null)
                            questPoints += research.GetQuestPoints(quest);
                    }
                }
            }

            Save();

            if (research == null)
                return default;

            return research.AwardLevelReward(result.score, firstClear, questPoints,
                definition.researchRewardMultiplier, definition.bonusResearchPoints, definition.repeatableReward);
        }

        public bool IsQuestCompleted(
            int levelIndex,
            LevelQuestDefinition quest)
        {
            var level = GetLevel(levelIndex);

            if (level == null)
                return false;

            return level.completedQuests.Contains(quest.name);
        }

        private LevelProgress GetOrCreateLevel(int levelIndex)
        {
            var level = GetLevel(levelIndex);

            if (level == null)
            {
                level = new LevelProgress
                {
                    levelIndex = levelIndex
                };

                data.levels.Add(level);
            }

            return level;
        }

        private LevelProgress GetLevel(int levelIndex)
        {
            return data.levels.Find(
                x => x.levelIndex == levelIndex);
        }

        private void Save()
        {
            string json =
                JsonUtility.ToJson(data, true);

            File.WriteAllText(savePath, json);
        }

        private void Load()
        {
            if (!File.Exists(savePath))
            {
                data = new LevelProgressSaveData();
                Save();
                return;
            }

            try
            {
                string json = File.ReadAllText(savePath);

                data =
                    JsonUtility.FromJson<LevelProgressSaveData>(json);

                if (data == null)
                    data = new LevelProgressSaveData();
            }
            catch
            {
                data = new LevelProgressSaveData();
            }

            // Alte Savegames kennen die neuen Listen nicht
            if (data.ownedWeapons == null) data.ownedWeapons = new List<string>();
            if (data.ownedContent == null) data.ownedContent = new List<string>();
            if (data.seenUnlocks == null) data.seenUnlocks = new List<string>();
            if (data.levels == null) data.levels = new List<LevelProgress>();
        }
    }
}
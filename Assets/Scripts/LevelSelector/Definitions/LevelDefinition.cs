using System.Collections.Generic;
using ScriptableObjects;
using UnityEngine;

namespace LevelSelector.Definitions
{
    [CreateAssetMenu(
        fileName = "LevelDefinition",
        menuName = "TowerDefense/Levels/Level Definition")]
    public class LevelDefinition : ScriptableObject
    {
        [Header("Level")]
        public int levelIndex;
        public string levelName;
        [TextArea]
        public string description;

        [Header("Loadout")]
        public List<WeaponDefinition> availableWeapons = new();
        public List<PerkDefinition> availablePerks = new();
        public List<MutatorDefinition> availableMutators = new();

        [Header("Quests")]
        public List<LevelQuestDefinition> quests = new();

        [Header("Vorschau")]
        [Tooltip("Gegner, die im Loadout-Screen als Vorschau erscheinen (Klick zeigt ihre Werte).")]
        public List<EnemyConfig> enemyPreview = new();
        
        [Header("Research Points")]
        [Tooltip("Faktor auf Basis- und Score-Belohnung (z. B. 1.5 für schwerere Missionen)")]
        [Min(0f)] public float researchRewardMultiplier = 1f;
        [Tooltip("Fester Zusatzbonus beim Erstabschluss")]
        [Min(0)] public int bonusResearchPoints = 0;
        [Tooltip("An: auch Wiederholungen geben Punkte (ResearchManager > Points Repeat Clear). Aus: nur der Erstabschluss.")]
        public bool repeatableReward = false;
    }
}
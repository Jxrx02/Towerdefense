using System;
using System.Collections.Generic;
using UnityEngine;

namespace LevelSelector.Definitions
{
    /// <summary>
    /// Spieler-Level mit Freischaltungen (Perks, Waffen, Mutatoren). Einzige Stelle, an der festgelegt wird,
    /// auf welchem Heldenlevel etwas verfügbar wird, was es kostet und was vorher besessen werden muss.
    /// Das Asset muss unter Assets/Resources/PlayerProgression.asset liegen.
    ///
    ///   levels         Heldenstufe, ab der ein Inhalt verfügbar ist (Perk, Mutatoren, Waffen je Stufe).
    ///   nodeSettings   Optional pro Inhalt: Preis in Forschungspunkten und Voraussetzungen (andere Inhalte).
    ///
    /// Ein Inhalt ist verfügbar, wenn Heldenstufe UND alle Voraussetzungen erreicht sind. Gekauft wird mit
    /// Forschungspunkten. Preis 0 = kostenlos (sofort im Besitz, sobald verfügbar).
    /// Inhalte, die in keiner Stufe stehen, sind von Beginn an verfügbar.
    /// </summary>
    [CreateAssetMenu(fileName = "PlayerProgression", menuName = "TowerDefense/Progression/Player Progression")]
    public class PlayerProgressionDefinition : ScriptableObject
    {
        [Tooltip("XP pro Score-Punkt. Beispiel: 0.25 bei 5000 Score = 1250 XP.")]
        public float xpPerScorePoint = 0.25f;

        [Tooltip("Eintrag 0 = Stufe 1, Eintrag 1 = Stufe 2, ...")]
        public List<ProgressionLevel> levels = new();

        [Header("Preise und Voraussetzungen")]
        [Tooltip("Standardpreis (Forschungspunkte) für Perks ohne eigenen Eintrag. 0 = kostenlos.")]
        [Min(0)] public int defaultPerkCost = 0;

        [Tooltip("Standardpreis (Forschungspunkte) für Mutatoren ohne eigenen Eintrag. 0 = kostenlos.")]
        [Min(0)] public int defaultMutatorCost = 0;

        [Tooltip("Optional: eigener Preis und Voraussetzungen pro Perk, Mutator oder Waffe.")]
        public List<ProgressionNodeSettings> nodeSettings = new();

        public ProgressionNodeSettings GetSettings(UnityEngine.Object content)
        {
            if (content == null || nodeSettings == null) return null;

            foreach (ProgressionNodeSettings settings in nodeSettings)
                if (settings != null && settings.content == content)
                    return settings;

            return null;
        }

        /// <summary>Heldenstufe, ab der der Inhalt verfügbar ist. 0 = steht in keiner Stufe (von Beginn an).</summary>
        public int GetUnlockLevel(UnityEngine.Object content)
        {
            if (content == null || levels == null) return 0;

            for (int i = 0; i < levels.Count; i++)
            {
                ProgressionLevel level = levels[i];

                if (level.unlockPerk == content ||
                    Contains(level.unlockWeapons, content) ||
                    Contains(level.unlockMutators, content))
                    return i + 1;
            }

            return 0;
        }

        private static bool Contains<T>(List<T> list, UnityEngine.Object content) where T : UnityEngine.Object
        {
            if (list == null) return false;

            foreach (T item in list)
                if (item == content) return true;

            return false;
        }

        private void OnValidate()
        {
            if (nodeSettings == null) return;

            foreach (ProgressionNodeSettings settings in nodeSettings)
            {
                if (settings == null || settings.content == null || settings.requires == null) continue;

                int level = GetUnlockLevel(settings.content);

                foreach (UnityEngine.Object requirement in settings.requires)
                {
                    if (requirement == null) continue;

                    if (requirement == settings.content)
                        Debug.LogWarning($"PlayerProgression: '{settings.content.name}' verlangt sich selbst.", this);
                    else if (GetUnlockLevel(requirement) > Mathf.Max(1, level))
                        Debug.LogWarning($"PlayerProgression: '{settings.content.name}' (Stufe {level}) verlangt " +
                                         $"'{requirement.name}', das erst auf einer höheren Stufe verfügbar wird.", this);
                }
            }
        }
    }

    [Serializable]
    public class ProgressionLevel
    {
        [Tooltip("XP, die von der vorherigen Stufe bis zu dieser Stufe nötig sind. Stufe 1: egal (0).")]
        public int xpRequired = 1500;

        [Tooltip("Perk, der mit dieser Stufe verfügbar wird (leer = keiner).")]
        public PerkDefinition unlockPerk;

        [Tooltip("Mutatoren, die mit dieser Stufe verfügbar werden.")]
        public List<MutatorDefinition> unlockMutators = new();

        [Tooltip("Waffen, die mit dieser Stufe verfügbar werden.")]
        public List<WeaponDefinition> unlockWeapons = new();
    }

    /// <summary>Preis und Voraussetzungen eines einzelnen Inhalts (Perk, Mutator oder Waffe).</summary>
    [Serializable]
    public class ProgressionNodeSettings
    {
        [Tooltip("PerkDefinition, MutatorDefinition oder WeaponDefinition")]
        public ScriptableObject content;

        [Tooltip("Preis in Forschungspunkten. -1 = Standard (Waffe: WeaponDefinition.purchaseCost, sonst der Standardpreis oben). 0 = kostenlos.")]
        [Min(-1)] public int researchCost = -1;

        [Tooltip("Diese Inhalte müssen vorher im Besitz sein. Daraus entstehen die Verbindungen im Baum.")]
        public List<ScriptableObject> requires = new();
    }
}
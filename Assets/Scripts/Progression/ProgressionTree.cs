using System.Collections.Generic;
using LevelSelector.Definitions;
using UnityEngine;

namespace LevelSelector
{
    public enum BranchSide
    {
        Up,
        Down
    }

    /// <summary>Ein Knoten im Baum: entweder ein Stufen-Hub auf der Hauptlinie oder ein Inhalt (Waffe, Perk, Mutator).</summary>
    public sealed class ProgressionNode
    {
        public ProgressionUnlock unlock;
        public UnlockKind kind;

        /// <summary>Heldenstufe (1-basiert) = Spalte im Baum.</summary>
        public int column;
        public int order;

        public bool isHub;
        public bool visible;

        // Ergebnis von Layout()
        public BranchSide side;
        public int row;                // 1 = direkt an der Hauptlinie, nach außen aufsteigend
        public Vector2 position;       // Mitte (x nach rechts, y nach unten negativ, Ursprung links oben)

        /// <summary>Inhalte, die vorher im Besitz sein müssen (aus PlayerProgressionDefinition.nodeSettings).</summary>
        public readonly List<ProgressionNode> requires = new();
        public readonly List<ProgressionNode> requiredBy = new();

        public UnityEngine.Object Content => unlock.definition;
    }

    /// <summary>
    /// Baum aus den Daten der PlayerProgressionDefinition. Keine Position wird von Hand gesetzt:
    ///
    ///   Hauptlinie   Heldenstufen als Hubs von links nach rechts
    ///   Äste         jeder Inhalt hängt in der Spalte seiner Stufe an der Hauptlinie. Waffen wachsen nach oben,
    ///                Perks und Mutatoren nach unten (BranchSide). Reihenfolge: Art, dann Reihenfolge in der Definition,
    ///                Inhalte nach ihren Voraussetzungen derselben Spalte.
    ///   Verbindungen Voraussetzungen (nodeSettings.requires) werden zusätzlich als eigene Linien gezeichnet.
    ///
    /// Layout() kann mit einer Auswahl sichtbarer Arten neu aufgerufen werden (Kategorie-Filter): die Äste rücken zusammen.
    /// </summary>
    public sealed class ProgressionTree
    {
        public const float ColumnWidth = 190f;
        public const float RowHeight = 94f;
        public const float NodeSize = 64f;
        public const float HubSize = 54f;
        public const float Margin = 110f;

        public static readonly UnlockKind[] KindOrder = { UnlockKind.Weapon, UnlockKind.Perk, UnlockKind.Mutator };

        public readonly List<ProgressionNode> nodes = new();   // nur Inhalte
        public readonly List<ProgressionNode> hubs = new();    // Index 0 = Stufe 1

        private readonly Dictionary<UnityEngine.Object, ProgressionNode> byContent = new();

        public int LevelCount { get; private set; }
        public Vector2 Size { get; private set; }
        public float SpineY { get; private set; }

        public static float ColumnX(int level) => Margin + level * ColumnWidth;

        public static BranchSide SideOf(UnlockKind kind) => kind == UnlockKind.Weapon ? BranchSide.Up : BranchSide.Down;

        // ── Aufbau ────────────────────────────────────────────────

        public static ProgressionTree Build(PlayerProgressionDefinition definition)
        {
            var tree = new ProgressionTree();
            if (definition == null || definition.levels == null) return tree;

            tree.LevelCount = definition.levels.Count;

            for (int level = 1; level <= tree.LevelCount; level++)
                tree.hubs.Add(new ProgressionNode { isHub = true, column = level, visible = true });

            for (int i = 0; i < definition.levels.Count; i++)
            {
                ProgressionLevel entry = definition.levels[i];

                tree.Add(entry.unlockPerk);
                foreach (WeaponDefinition weapon in entry.unlockWeapons) tree.Add(weapon);
                foreach (MutatorDefinition mutator in entry.unlockMutators) tree.Add(mutator);
            }

            // Inhalte, die nur in nodeSettings vorkommen, sowie Voraussetzungen ohne eigene Stufe
            foreach (ProgressionNodeSettings settings in definition.nodeSettings)
                if (settings != null && settings.content != null)
                    tree.Add(settings.content);

            foreach (ProgressionNodeSettings settings in definition.nodeSettings)
            {
                if (settings == null || settings.content == null || settings.requires == null) continue;
                if (!tree.byContent.TryGetValue(settings.content, out ProgressionNode node)) continue;

                foreach (ScriptableObject requirement in settings.requires)
                {
                    if (requirement == null || requirement == settings.content) continue;
                    if (!tree.byContent.TryGetValue(requirement, out ProgressionNode parent)) parent = tree.Add(requirement);
                    if (parent == null || node.requires.Contains(parent)) continue;

                    node.requires.Add(parent);
                    parent.requiredBy.Add(node);
                }
            }

            return tree;
        }

        private ProgressionNode Add(UnityEngine.Object content)
        {
            if (content == null) return null;
            if (byContent.TryGetValue(content, out ProgressionNode existing)) return existing;

            ProgressionUnlock unlock = PlayerProgress.Describe(content);
            if (unlock.definition == null) return null;   // kein Perk, Mutator oder Waffe

            var node = new ProgressionNode
            {
                unlock = unlock,
                kind = unlock.kind,
                column = Mathf.Max(1, unlock.unlockLevel),
                order = nodes.Count
            };

            nodes.Add(node);
            byContent[content] = node;
            return node;
        }

        // ── Layout ────────────────────────────────────────────────

        /// <param name="visibleKinds">null = alle Arten. Sonst nur diese (Kategorie-Filter).</param>
        public void Layout(ICollection<UnlockKind> visibleKinds)
        {
            var stacks = new Dictionary<(int column, BranchSide side), List<ProgressionNode>>();
            int columns = Mathf.Max(1, LevelCount);

            foreach (ProgressionNode node in nodes)
            {
                node.visible = visibleKinds == null || visibleKinds.Contains(node.kind);
                if (!node.visible) continue;

                node.side = SideOf(node.kind);
                columns = Mathf.Max(columns, node.column);

                var key = (node.column, node.side);
                if (!stacks.TryGetValue(key, out List<ProgressionNode> stack))
                    stacks[key] = stack = new List<ProgressionNode>();

                stack.Add(node);
            }

            int maxUp = 1, maxDown = 1;

            foreach (var pair in stacks)
            {
                List<ProgressionNode> stack = pair.Value;

                stack.Sort((a, b) =>
                {
                    int kind = System.Array.IndexOf(KindOrder, a.kind).CompareTo(System.Array.IndexOf(KindOrder, b.kind));
                    return kind != 0 ? kind : a.order.CompareTo(b.order);
                });

                SortByRequirements(stack);

                for (int i = 0; i < stack.Count; i++)
                    stack[i].row = i + 1;

                if (pair.Key.side == BranchSide.Up) maxUp = Mathf.Max(maxUp, stack.Count);
                else maxDown = Mathf.Max(maxDown, stack.Count);
            }

            SpineY = -(Margin + maxUp * RowHeight);

            foreach (ProgressionNode node in nodes)
            {
                if (!node.visible) continue;

                float offset = node.row * RowHeight;
                node.position = new Vector2(ColumnX(node.column),
                    node.side == BranchSide.Up ? SpineY + offset : SpineY - offset);
            }

            foreach (ProgressionNode hub in hubs)
                hub.position = new Vector2(ColumnX(hub.column), SpineY);

            Size = new Vector2(ColumnX(columns) + ColumnWidth + Margin, -SpineY + maxDown * RowHeight + Margin);
        }

        /// <summary>Ein Inhalt steht in seiner Spalte hinter seiner Voraussetzung (falls diese im selben Ast liegt).</summary>
        private static void SortByRequirements(List<ProgressionNode> stack)
        {
            int guard = stack.Count * stack.Count + 1;
            bool moved;

            do
            {
                moved = false;

                for (int i = 0; i < stack.Count && !moved; i++)
                {
                    foreach (ProgressionNode requirement in stack[i].requires)
                    {
                        int j = stack.IndexOf(requirement);
                        if (j <= i) continue;

                        ProgressionNode node = stack[i];
                        stack.RemoveAt(i);
                        stack.Insert(j, node);   // nach dem Entfernen steht die Voraussetzung auf j - 1
                        moved = true;
                        break;
                    }
                }
            }
            while (moved && guard-- > 0);
        }
    }
}
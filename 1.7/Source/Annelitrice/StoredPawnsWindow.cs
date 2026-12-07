using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using RimWorld;
using UnityEngine;
using Verse;

namespace Annelitrice
{
    internal sealed class StoredPawnsWindow : Window
    {
        private const float RowHeight = 32f;
        private const float SkillRowHeight = 24f;
        private const float DetailHeaderHeight = 71f;
        private const float ScreenMargin = 8f;
        private const float ScrollBarWidth = 16f;
        private const float MinimumTableWidth = 800f;
        private const float FilterRowHeight = 56f;
        private const long RefreshIntervalMilliseconds = 500;
        private const string NoValue = "—";
        private static readonly Regex Digits = new Regex("^[0-9]*$");
        private static Vector2? lastPosition;

        private enum Stage { Any, Corpse, Egg, Larva, Pupa }
        private enum ItemStatus { Any, Allowed, Disallowed }
        private enum SortColumn { Name, Age, Skill }

        private readonly Thing focus;
        private readonly List<Entry> entries = new List<Entry>();
        private readonly List<Trait> requiredTraits = new List<Trait>();
        private readonly List<Trait> excludedTraits = new List<Trait>();
        private readonly List<SkillDef> skillOptions;

        private Map map;
        private long nextRefreshAt;
        private Vector2 scroll;
        private Vector2 filterScroll;
        private bool showFilters = true;
        private Thing expanded;
        private bool scrollToFocus = true;
        private Stage stage;
        private ItemStatus itemStatus;
        private SortColumn sortColumn;
        private bool descending;
        private bool showEmpty = true;
        private bool filterByFaction;
        private Faction faction;
        private string search = "";
        private string minAge = "";
        private string maxAge = "";
        private string minSkill = "";
        private SkillDef skill = SkillDefOf.Crafting;

        internal StoredPawnsWindow(Map map, Thing focus)
        {
            this.focus = focus;
            doCloseX = true;
            draggable = true;
            closeOnAccept = false;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = false;
            forcePause = false;
            preventCameraMotion = false;

            RefreshMap(map, Environment.TickCount64);
            skillOptions = DefDatabase<SkillDef>.AllDefsListForReading
                .OrderBy(def => def.label, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        public override Vector2 InitialSize => FitWindow(Vector2.zero, UI.screenWidth, UI.screenHeight).size;

        protected override void SetInitialSizeAndPosition()
        {
            base.SetInitialSizeAndPosition();
            windowRect = FitWindow(lastPosition ?? windowRect.position, UI.screenWidth, UI.screenHeight);
        }

        public override void WindowUpdate()
        {
            base.WindowUpdate();
            windowRect = FitWindow(windowRect.position, UI.screenWidth, UI.screenHeight);
        }

        public override void PostClose()
        {
            lastPosition = windowRect.position;
            base.PostClose();
        }

        private static Rect FitWindow(Vector2 position, int screenWidth, int screenHeight)
        {
            float width = Mathf.Clamp(screenWidth - 2 * ScreenMargin, 1, 1080);
            float height = Mathf.Clamp(screenHeight - 2 * ScreenMargin, 1, 680);
            float x = Mathf.Clamp(position.x, ScreenMargin, Mathf.Max(ScreenMargin, screenWidth - width - ScreenMargin));
            float y = Mathf.Clamp(position.y, ScreenMargin, Mathf.Max(ScreenMargin, screenHeight - height - ScreenMargin));
            return new Rect(x, y, width, height);
        }

        private static string Label(string key) => ("Anneli.StoredPawns." + key).Translate();

        private void RefreshMap(Map currentMap, long now)
        {
            if (map != currentMap)
            {
                map = currentMap;
                expanded = null;
                scroll = Vector2.zero;
            }
            else if (now < nextRefreshAt)
            {
                return;
            }

            nextRefreshAt = now + RefreshIntervalMilliseconds;
            entries.Clear();
            if (map == null)
                return;

            AddEntries(AnnelitriceDefOf.AnnelitriceCorpse, Stage.Corpse);
            AddEntries(AnnelitriceDefOf.Anneli_ColonistEgg, Stage.Egg);
            AddEntries(AnnelitriceDefOf.Anneli_OutsiderEgg, Stage.Egg);
            AddEntries(AnnelitriceDefOf.AnnelitriceLarvaAsAnimal, Stage.Larva);
            AddEntries(AnnelitriceDefOf.Anneli_Pupa, Stage.Pupa);
        }

        private void AddEntries(ThingDef def, Stage entryStage)
        {
            if (def == null)
                return;

            foreach (Thing thing in map.listerThings.ThingsOfDef(def))
            {
                if (thing.Spawned && !thing.Position.Fogged(map))
                    entries.Add(new Entry(thing, entryStage));
            }
        }

        public override void DoWindowContents(Rect inRect)
        {
            RefreshMap(Find.CurrentMap, Environment.TickCount64);

            GameFont previousFont = Text.Font;
            TextAnchor previousAnchor = Text.Anchor;
            bool previousWrap = Text.WordWrap;
            Thing jumpTo;
            try
            {
                Text.Anchor = TextAnchor.UpperLeft;
                Text.WordWrap = false;
                float toggleWidth = Mathf.Min(146f, inRect.width * .33f);
                Rect toggle = new Rect(inRect.width - toggleWidth - 18f, 1, toggleWidth, 29);
                Text.Font = GameFont.Medium;
                DrawCell(new Rect(0, 0, toggle.x - 8f, 34), Label("Title"));
                Text.Font = GameFont.Small;
                if (Widgets.ButtonText(toggle, Label(showFilters ? "HideFilters" : "ShowFilters")))
                    showFilters = !showFilters;

                int columns = inRect.width < 740f ? 2 : 4;
                float filterContentHeight = 12 / columns * FilterRowHeight;
                float filterHeight = showFilters ? Mathf.Clamp(inRect.height - 220f, 0, filterContentHeight) : 0;
                float y = 38f;
                if (filterHeight > 0)
                {
                    DrawFilters(new Rect(0, y, inRect.width, filterHeight), columns, filterContentHeight);
                    y += filterHeight + 6f;
                }

                List<Entry> matches = GetMatches();
                if (DrawBatchButtons(new Rect(0, y, inRect.width, RowHeight), matches))
                    matches = GetMatches();

                y += RowHeight + 6f;
                float headerWidth = inRect.width - ScrollBarWidth;
                float tableWidth = Mathf.Max(MinimumTableWidth, headerWidth);
                scroll.x = Mathf.Clamp(scroll.x, 0, tableWidth - headerWidth);
                GUI.BeginGroup(new Rect(0, y, headerWidth, RowHeight));
                try
                {
                    if (DrawHeader(new Rect(-scroll.x, 0, tableWidth, RowHeight)))
                        matches = GetMatches();
                }
                finally
                {
                    GUI.EndGroup();
                }

                y += RowHeight + 2f;
                jumpTo = DrawRows(new Rect(0, y, inRect.width, Mathf.Max(1f, inRect.height - y)), tableWidth, matches);
            }
            finally
            {
                Text.Font = previousFont;
                Text.Anchor = previousAnchor;
                Text.WordWrap = previousWrap;
            }

            if (jumpTo != null && jumpTo.Spawned && jumpTo.Map == map)
            {
                Close();
                CameraJumper.TryJumpAndSelect(jumpTo);
            }
        }

        private void DrawFilters(Rect viewport, int columns, float contentHeight)
        {
            bool needsScroll = contentHeight > viewport.height;
            float width = viewport.width - (needsScroll ? ScrollBarWidth : 0f);
            float fieldWidth = (width - 10f * (columns - 1)) / columns;
            float step = fieldWidth + 10f;

            Rect Slot(int index) => new Rect(index % columns * step, index / columns * FilterRowHeight, fieldWidth, 50f);
            Rect Field(int index, string key)
            {
                Rect slot = Slot(index);
                DrawCell(new Rect(slot.x, slot.y, slot.width, 22), Label(key));
                return new Rect(slot.x, slot.y + 22, slot.width, 28);
            }

            filterScroll.y = Mathf.Clamp(filterScroll.y, 0, Mathf.Max(0, contentHeight - viewport.height));
            Widgets.BeginScrollView(viewport, ref filterScroll, new Rect(0, 0, width, contentHeight));
            try
            {
                Rect searchBox = Field(0, "Search");
                search = Widgets.TextField(searchBox, search, 100);
                TooltipHandler.TipRegion(searchBox, Label("SearchTip"));

                if (Widgets.ButtonText(Field(1, "Stage"), Label(stage.ToString())))
                    ShowOptions(new[] { Stage.Any, Stage.Corpse, Stage.Egg, Stage.Larva, Stage.Pupa },
                        value => Label(value.ToString()), value => stage = value);

                if (Widgets.ButtonText(Field(2, "ItemStatus"), Label(itemStatus.ToString())))
                    ShowOptions(new[] { ItemStatus.Any, ItemStatus.Allowed, ItemStatus.Disallowed },
                        value => Label(value.ToString()), value => itemStatus = value);

                Rect empty = Slot(3);
                Rect emptyToggle = new Rect(empty.x, empty.y + 22, empty.width, 28);
                string emptyLabel = Label("ShowEmpty");
                Widgets.CheckboxLabeled(emptyToggle, emptyLabel.Truncate(empty.width - 28, null), ref showEmpty);
                TooltipHandler.TipRegion(emptyToggle, emptyLabel);

                DrawTraitFilter(Field(4, "RequiredTraits"), requiredTraits, excludedTraits);
                DrawTraitFilter(Field(5, "ExcludedTraits"), excludedTraits, requiredTraits);

                Rect skillPicker = Field(6, "Skill");
                if (Widgets.ButtonText(skillPicker, skill.LabelCap.Truncate(skillPicker.width - 12, null)))
                    ShowOptions(skillOptions, def => def.LabelCap, def => skill = def);

                minSkill = Widgets.TextField(Field(7, "MinSkill"), minSkill, 3, Digits);
                minAge = Widgets.TextField(Field(8, "MinAge"), minAge, 6, Digits);
                maxAge = Widgets.TextField(Field(9, "MaxAge"), maxAge, 6, Digits);
                DrawFactionFilter(Field(10, "Faction"));
                Rect reset = Slot(11);
                if (Widgets.ButtonText(new Rect(reset.x, reset.y + 22, reset.width, 28), Label("ResetFilters")))
                    ResetFilters();
            }
            finally
            {
                Widgets.EndScrollView();
            }
        }

        private void ResetFilters()
        {
            search = minAge = maxAge = minSkill = "";
            stage = Stage.Any;
            itemStatus = ItemStatus.Any;
            showEmpty = true;
            SetFactionFilter(false, null);
            requiredTraits.Clear();
            excludedTraits.Clear();
            scroll = Vector2.zero;
        }

        private void DrawFactionFilter(Rect rect)
        {
            string selection = filterByFaction ? faction?.Name ?? Label("NoFaction") : Label("Any");
            string clipped = selection.Truncate(rect.width - 12, null);
            if (clipped != selection)
                TooltipHandler.TipRegion(rect, selection);
            if (!Widgets.ButtonText(rect, clipped))
                return;

            List<FloatMenuOption> options = new List<FloatMenuOption>
            {
                new FloatMenuOption(Label("Any"), () => SetFactionFilter(false, null)),
                new FloatMenuOption(Label("NoFaction"), () => SetFactionFilter(true, null))
            };
            IEnumerable<Faction> factions = entries.Select(entry => entry.Faction)
                .Append(faction)
                .Where(value => value != null)
                .Distinct()
                .OrderBy(value => value.Name, StringComparer.CurrentCultureIgnoreCase);
            options.AddRange(factions.Select(value =>
                new FloatMenuOption(value.Name, () => SetFactionFilter(true, value))));
            Find.WindowStack.Add(new FloatMenu(options));
        }

        private void SetFactionFilter(bool active, Faction value)
        {
            filterByFaction = active;
            faction = value;
        }

        private void DrawTraitFilter(Rect rect, List<Trait> selected, List<Trait> other)
        {
            string summary = selected.Count == 0 ? Label("Any") : string.Join(", ", selected.Select(trait => trait.LabelCap));
            if (selected.Count > 0)
                TooltipHandler.TipRegion(rect, summary);
            if (!Widgets.ButtonText(rect, summary.Truncate(rect.width - 12, null)))
                return;

            List<FloatMenuOption> options = new List<FloatMenuOption>
            {
                new FloatMenuOption(Label("ClearTraits"), selected.Clear)
            };
            IEnumerable<Trait> traits = entries.SelectMany(entry => entry.Traits)
                .Concat(requiredTraits)
                .Concat(excludedTraits)
                .GroupBy(trait => (trait.def, trait.Degree))
                .Select(group => group.First())
                .OrderBy(trait => trait.Label, StringComparer.CurrentCultureIgnoreCase);
            foreach (Trait trait in traits)
            {
                string marker = selected.Any(choice => SameTrait(choice, trait)) ? "[✓] " : "[ ] ";
                options.Add(new FloatMenuOption(marker + trait.LabelCap, () =>
                {
                    if (selected.RemoveAll(choice => SameTrait(choice, trait)) == 0)
                    {
                        selected.Add(trait);
                        other.RemoveAll(choice => SameTrait(choice, trait));
                    }
                }));
            }
            Find.WindowStack.Add(new FloatMenu(options));
        }

        private static bool SameTrait(Trait first, Trait second) => first.def == second.def && first.Degree == second.Degree;

        private static void ShowOptions<T>(IEnumerable<T> values, Func<T, string> label, Action<T> select)
        {
            Find.WindowStack.Add(new FloatMenu(values.Select(value =>
                new FloatMenuOption(label(value), () => select(value))).ToList()));
        }

        private List<Entry> GetMatches()
        {
            string query = search.Trim();
            int? minimumAge = int.TryParse(minAge, out int min) ? min : null;
            int? maximumAge = int.TryParse(maxAge, out int max) ? max : null;
            int? minimumSkill = int.TryParse(minSkill, out int level) ? level : null;

            IEnumerable<Entry> matches = entries.Where(entry => entry.Thing.Spawned && entry.Thing.Map == map
                && (stage == Stage.Any || stage == entry.Stage)
                && (showEmpty || entry.Pawn != null)
                && (!filterByFaction || entry.Pawn != null && entry.Faction == faction)
                && (itemStatus == ItemStatus.Any || entry.Forbiddable != null
                    && entry.Forbiddable.Forbidden == (itemStatus == ItemStatus.Disallowed))
                && (query.Length == 0 || entry.Name.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0
                    || entry.Kind.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0)
                && (!minimumAge.HasValue || entry.Age >= minimumAge.Value)
                && (!maximumAge.HasValue || entry.Age <= maximumAge.Value)
                && (!minimumSkill.HasValue || entry.Skill(skill)?.Level >= minimumSkill.Value)
                && requiredTraits.All(trait => entry.HasTrait(trait))
                && !excludedTraits.Any(trait => entry.HasTrait(trait)));

            if (sortColumn == SortColumn.Name)
                return (descending ? matches.OrderByDescending(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase)
                    : matches.OrderBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase)).ToList();

            Func<Entry, int?> sortValue = sortColumn == SortColumn.Age
                ? entry => entry.Age
                : entry => entry.Skill(skill)?.Level;
            IOrderedEnumerable<Entry> presentFirst = matches.OrderBy(entry => !sortValue(entry).HasValue);
            IOrderedEnumerable<Entry> ordered = descending
                ? presentFirst.ThenByDescending(sortValue) : presentFirst.ThenBy(sortValue);
            return ordered.ThenBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        private bool DrawBatchButtons(Rect row, List<Entry> matches)
        {
            int toAllow = matches.Count(entry => entry.CanBatchSetStatus && entry.Forbiddable.Forbidden);
            int toDisallow = matches.Count(entry => entry.CanBatchSetStatus && !entry.Forbiddable.Forbidden);
            float buttonWidth = row.width * (row.width < 740f ? 0.40f : 0.30f);
            Rect allowRect = new Rect(row.x, row.y, buttonWidth, row.height);
            Rect disallowRect = new Rect(row.x + buttonWidth + 8, row.y, buttonWidth, row.height);
            TooltipHandler.TipRegion(allowRect, Label("BatchTip"));
            TooltipHandler.TipRegion(disallowRect, Label("BatchTip"));
            bool allow = Widgets.ButtonText(allowRect,
                "Anneli.StoredPawns.AllowFiltered".Translate(toAllow), active: toAllow > 0);
            bool disallow = Widgets.ButtonText(disallowRect,
                "Anneli.StoredPawns.DisallowFiltered".Translate(toDisallow), active: toDisallow > 0);
            DrawCell(new Rect(row.x + buttonWidth * 2 + 18, row.y, row.width - buttonWidth * 2 - 18, row.height),
                "Anneli.StoredPawns.Matching".Translate(matches.Count));

            if (allow || disallow)
                SetStatus(matches, disallow);
            return allow || disallow;
        }

        private static void SetStatus(IEnumerable<Entry> matches, bool forbidden)
        {
            foreach (Entry entry in matches)
            {
                if (entry.Thing.Spawned && entry.CanBatchSetStatus && entry.Forbiddable.Forbidden != forbidden)
                    entry.Thing.SetForbidden(forbidden);
            }
        }

        private bool DrawHeader(Rect row)
        {
            Widgets.DrawMenuSection(row);
            bool changed = DrawSortButton(Cell(row, 0f, .21f), Label("Pawn"), SortColumn.Name);
            DrawCell(Cell(row, .21f, .30f), Label("Stage"));
            changed |= DrawSortButton(Cell(row, .30f, .37f), Label("Age"), SortColumn.Age);
            DrawCell(Cell(row, .37f, .61f), Label("Traits"));
            changed |= DrawSortButton(Cell(row, .61f, .73f), skill.LabelCap, SortColumn.Skill);
            DrawCell(Cell(row, .73f, .86f), Label("ItemStatus"));
            return changed;
        }

        private bool DrawSortButton(Rect rect, string title, SortColumn column)
        {
            string suffix = column == sortColumn ? (descending ? " ▼" : " ▲") : "";
            if (!Widgets.ButtonText(rect, title.Truncate(rect.width - 20, null) + suffix, drawBackground: false))
                return false;

            descending = column == sortColumn ? !descending : column != SortColumn.Name;
            sortColumn = column;
            return true;
        }

        private Thing DrawRows(Rect viewport, float width, List<Entry> matches)
        {
            if (matches.Count == 0)
            {
                DrawCell(new Rect(8, viewport.y + 10, viewport.width - 16, 30), Label("NoMatches"));
                return null;
            }

            int openIndex = matches.FindIndex(entry => entry.Thing == expanded);
            float detailsHeight = openIndex < 0 ? 0 : DetailHeight(matches[openIndex]);
            if (scrollToFocus)
            {
                int focusIndex = matches.FindIndex(entry => entry.Thing == focus);
                if (focusIndex >= 0)
                    scroll.y = Mathf.Max(0, focusIndex * RowHeight - viewport.height / 2);
                scrollToFocus = false;
            }

            Rect content = new Rect(0, 0, width, matches.Count * RowHeight + detailsHeight);
            bool horizontalScroll = width > viewport.width - (content.height > viewport.height ? ScrollBarWidth : 0f);
            float visibleHeight = viewport.height - (horizontalScroll ? ScrollBarWidth : 0f);
            scroll.y = Mathf.Clamp(scroll.y, 0, Mathf.Max(0, content.height - visibleHeight));
            Thing jumpTo = null;
            Widgets.BeginScrollView(viewport, ref scroll, content);
            try
            {
                float y = 0;
                for (int i = 0; i < matches.Count; i++)
                {
                    bool isExpanded = i == openIndex;
                    float height = RowHeight + (isExpanded ? detailsHeight : 0);
                    if (y > scroll.y + viewport.height)
                        break;
                    if (y + height >= scroll.y)
                    {
                        Entry entry = matches[i];
                        if (DrawRow(new Rect(0, y, width, RowHeight), entry, i, isExpanded))
                            jumpTo = entry.Thing;
                        if (isExpanded)
                            DrawDetails(new Rect(0, y + RowHeight, width, detailsHeight), entry);
                    }
                    y += height;
                }
            }
            finally
            {
                Widgets.EndScrollView();
            }
            return jumpTo;
        }

        private bool DrawRow(Rect row, Entry entry, int index, bool isExpanded)
        {
            if (entry.Thing == focus)
                Widgets.DrawBoxSolid(row, new Color(0.29f, 0.47f, 0.64f, 0.35f));
            else if (index % 2 == 0)
                Widgets.DrawBoxSolid(row, new Color(1f, 1f, 1f, 0.04f));

            DrawCell(Cell(row, 0f, .21f), entry.Name);
            DrawCell(Cell(row, .21f, .30f), Label(entry.Stage.ToString()));
            DrawCell(Cell(row, .30f, .37f), entry.Age?.ToString() ?? NoValue);
            DrawCell(Cell(row, .37f, .61f), entry.TraitLabel);
            DrawSkill(Cell(row, .61f, .73f), entry.Skill(skill));

            Rect status = Cell(row, .73f, .86f);
            if (entry.Forbiddable == null)
                DrawCell(status, NoValue);
            else if (Widgets.ButtonText(status, Label(entry.Forbiddable.Forbidden ? "Disallowed" : "Allowed")))
                entry.Thing.SetForbidden(!entry.Forbiddable.Forbidden);

            Rect details = Cell(row, .86f, .93f);
            if (entry.Pawn != null)
            {
                if (Widgets.ButtonText(details, isExpanded ? "−" : "+"))
                    expanded = isExpanded ? null : entry.Thing;
                TooltipHandler.TipRegion(details, Label("DetailsTip"));
            }

            Rect jump = Cell(row, .93f, 1f);
            TooltipHandler.TipRegion(jump, Label("LocateTip"));
            return Widgets.ButtonText(jump, Label("Locate"));
        }

        private static float DetailHeight(Entry entry) =>
            DetailHeaderHeight + 5f + Math.Max(1, (entry.Skills.Count + 2) / 3) * SkillRowHeight;

        private static void DrawDetails(Rect row, Entry entry)
        {
            Widgets.DrawMenuSection(row);
            Rect name = new Rect(row.x + 10, row.y + 4, row.width - 20, 22);
            DrawCell(name, "Anneli.StoredPawns.PawnKind".Translate(entry.Kind));
            name.y += 22;
            DrawCell(name, "Anneli.StoredPawns.FactionDetails".Translate(entry.Faction?.Name ?? Label("NoFaction")));
            name.y += 22;
            DrawCell(name, "Anneli.StoredPawns.TraitDetails".Translate(entry.TraitLabel));

            if (entry.Skills.Count == 0)
                DrawCell(new Rect(name.x, row.y + DetailHeaderHeight, name.width, SkillRowHeight), Label("NoSkills"));

            float width = (row.width - 20) / 3f;
            for (int i = 0; i < entry.Skills.Count; i++)
            {
                Rect skillRow = new Rect(name.x + (i % 3) * width,
                    row.y + DetailHeaderHeight + (i / 3) * SkillRowHeight, width, SkillRowHeight);
                SkillRecord record = entry.Skills[i];
                DrawCell(Cell(skillRow, 0f, .72f), record.def.LabelCap);
                DrawSkill(Cell(skillRow, .72f, 1f), record);
            }
        }

        private static Rect Cell(Rect row, float start, float end) =>
            new Rect(row.x + row.width * start + 3, row.y + 2, row.width * (end - start) - 6, row.height - 4);

        private static void DrawCell(Rect rect, string value)
        {
            Text.Anchor = TextAnchor.MiddleLeft;
            string clipped = value.Truncate(rect.width - 3, null);
            Widgets.Label(rect, clipped);
            Text.Anchor = TextAnchor.UpperLeft;
            if (clipped != value)
                TooltipHandler.TipRegion(rect, value);
        }

        private static void DrawSkill(Rect rect, SkillRecord record)
        {
            if (record == null || record.TotallyDisabled)
            {
                DrawCell(rect, NoValue);
                return;
            }

            DrawCell(rect, record.Level.ToString());
            if (record.passion == Passion.Minor || record.passion == Passion.Major)
            {
                Texture2D icon = record.passion == Passion.Major ? SkillUI.PassionMajorIcon : SkillUI.PassionMinorIcon;
                Widgets.DrawTextureFitted(new Rect(rect.x + 22, rect.center.y - 8, 16, 16), icon, 1f);
            }
        }

        private sealed class Entry
        {
            internal readonly Thing Thing;
            internal readonly Stage Stage;
            internal readonly Pawn Pawn;
            internal readonly Faction Faction;
            internal readonly CompForbiddable Forbiddable;
            internal readonly string Name;
            internal readonly string Kind;
            internal readonly int? Age;
            internal readonly IReadOnlyList<Trait> Traits;
            internal readonly string TraitLabel;
            internal readonly IReadOnlyList<SkillRecord> Skills;

            internal bool CanBatchSetStatus => Forbiddable != null && (Stage == Stage.Egg || Stage == Stage.Pupa);

            internal Entry(Thing thing, Stage stage)
            {
                Thing = thing;
                Stage = stage;
                Pawn = thing is Corpse corpse ? corpse.InnerPawn : thing.TryGetComp<CompContainPawn>()?.ContainedPawn;
                Faction = Pawn?.Faction;
                Forbiddable = stage == Stage.Larva ? null : thing.TryGetComp<CompForbiddable>();
                Name = Pawn == null ? Label("Empty") : Pawn.LabelShortCap;
                Kind = Pawn?.kindDef == null ? NoValue : Pawn.kindDef.LabelCap;
                Age = Pawn?.ageTracker?.AgeBiologicalYears;
                Traits = (IReadOnlyList<Trait>)Pawn?.story?.traits?.allTraits ?? Array.Empty<Trait>();
                TraitLabel = Traits.Count == 0 ? NoValue : string.Join(", ", Traits.Select(trait => trait.LabelCap));
                Skills = (IReadOnlyList<SkillRecord>)Pawn?.skills?.skills ?? Array.Empty<SkillRecord>();
            }

            internal SkillRecord Skill(SkillDef def) => Skills.FirstOrDefault(record => record.def == def && !record.TotallyDisabled);
            internal bool HasTrait(Trait choice) => Traits.Any(trait => SameTrait(trait, choice));
        }
    }
}

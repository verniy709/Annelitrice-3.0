using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using NareisLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Annelitrice
{
    internal sealed class GlamourWindow : Window
    {
        private const float Gap = 8f;
        private const float MinimumSlotHeight = 76f;
        private const float GroupGap = 18f;
        private const float PreviewButtonHeight = 25f;
        private const float ControlGap = 4f;
        private const float ColorControlsInset = 5f;
        private const float PresetDeleteWidth = 26f;
        private const float CatalogIconSize = 64f;
        private const float TileHeight = 110f;
        private const float Scrollbar = 16f;
        private const float MinimumZoom = 0.62f;
        private const float MaximumZoom = 2.06f;
        private const float ZoomStep = 0.18f;
        private const float DefaultZoom = 1.08f;
        private static readonly Vector3 PortraitCameraOffset = new Vector3(0f, 0f, 0.02f);
        private static readonly string[] ColorLabels = { "R", "G", "B" };
        private static readonly Color OccupiedSlotColor = new Color(0.62f, 0.51f, 0.22f, 0.18f);
        private static GlamourPreset clipboard;
        private CompGlamour glamour;
        private Thing target;
        private readonly Dictionary<string, Look> catalog = new Dictionary<string, Look>();
        private readonly List<Apparel> lastWorn = new List<Apparel>();
        private readonly List<(int Group, Slot[] Slots)> slotRows = new List<(int, Slot[])>();
        private readonly Dictionary<ThingDef, Color32> defaultApparelColors = new Dictionary<ThingDef, Color32>();
        private readonly int[] colors = new int[3];
        private readonly string[] colorText = new string[3];
        private Slot activeSlot;
        private bool colorPending;
        private string search = "";
        private Vector2 wardrobeScroll;
        private Vector2 catalogScroll;
        private Rot4 facing = Rot4.South;
        private float portraitZoom = DefaultZoom;

        private enum GearDisplay { Equipped, Both, Glamour }

        private sealed class Look
        {
            internal readonly MultiTexDef Plan;
            internal readonly ThingDef Apparel;
            internal readonly GlamourSlot[] Slots;
            internal readonly bool HasVariants;

            internal Look(MultiTexDef plan, ThingDef apparel)
            {
                Plan = plan;
                Apparel = apparel;
                Slots = GlamourSlot.For(apparel).Distinct().ToArray();
                HasVariants = GlamourRendering.HasTextureVariants(plan);
            }
        }

        private sealed class Slot
        {
            internal readonly GlamourSlot Key;
            internal readonly List<Look> Looks = new List<Look>();
            internal readonly List<Apparel> Worn = new List<Apparel>();

            internal Slot(GlamourSlot key) => Key = key;
        }

        internal Pawn Pawn => glamour.Pawn;
        private bool CanEditPawn => CompGlamour.ForTarget(target) == glamour;
        public override Vector2 InitialSize => new Vector2(Mathf.Max(1f, Mathf.Min(1180f, UI.screenWidth - 16f)),
            Mathf.Max(1f, Mathf.Min(770f, UI.screenHeight - 16f)));

        internal GlamourWindow(CompGlamour glamour, Thing target)
        {
            BindTarget(glamour, target);
            doCloseX = true;
            draggable = true;
            closeOnAccept = false;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = false;
            forcePause = false;
            preventCameraMotion = false;
        }

        internal void ShowTarget(Thing nextTarget)
        {
            if (nextTarget == target)
                return;

            CompGlamour next = CompGlamour.ForTarget(nextTarget);
            if (next == null)
                return;

            CommitPendingColor();
            BindTarget(next, nextTarget);
        }

        private void FollowSelection(Selector selector)
        {
            if (selector?.SingleSelectedThing is Thing selected)
                ShowTarget(selected);
        }

        private void BindTarget(CompGlamour next, Thing nextTarget)
        {
            glamour = next;
            target = nextTarget;
            colorPending = false;
            InitializeColorFields();
            defaultApparelColors.Clear();
            catalog.Clear();
            if (CompGlamour.TryGetPlan(Pawn, out Dictionary<string, MultiTexDef> plan))
            {
                foreach (MultiTexDef entry in plan.Values)
                {
                    ThingDef apparel = CompGlamour.ApparelFor(entry);
                    if (apparel != null)
                        catalog[entry.defName] = new Look(entry, apparel);
                }
            }
            GlamourSlot? previousSlot = activeSlot?.Key;
            RebuildSlots();
            if (activeSlot?.Key != previousSlot)
            {
                search = "";
                catalogScroll = Vector2.zero;
            }
        }

        public override void WindowUpdate()
        {
            base.WindowUpdate();
            Vector2 size = InitialSize;
            windowRect = new Rect(
                Mathf.Clamp(windowRect.x, 0f, Mathf.Max(0f, UI.screenWidth - size.x)),
                Mathf.Clamp(windowRect.y, 0f, Mathf.Max(0f, UI.screenHeight - size.y)), size.x, size.y);
        }

        private void RebuildSlots()
        {
            var byKey = new Dictionary<GlamourSlot, Slot>();
            Slot GetSlot(GlamourSlot key)
            {
                if (!byKey.TryGetValue(key, out Slot value))
                    byKey[key] = value = new Slot(key);
                return value;
            }

            foreach (Look look in catalog.Values.OrderBy(look => look.Apparel.label, StringComparer.CurrentCultureIgnoreCase))
                foreach (GlamourSlot key in look.Slots)
                    GetSlot(key).Looks.Add(look);

            lastWorn.Clear();
            if (Pawn.apparel != null)
                lastWorn.AddRange(Pawn.apparel.WornApparel);
            foreach (Apparel apparel in lastWorn)
            {
                foreach (GlamourSlot key in GlamourSlot.For(apparel.def).Distinct())
                    GetSlot(key).Worn.Add(apparel);
            }

            GlamourSlot? previous = activeSlot?.Key;
            slotRows.Clear();
            var placed = new HashSet<GlamourSlot>();
            foreach (var row in GlamourSlot.ReferenceRows)
            {
                var rowSlots = new List<Slot>();
                foreach (var entry in row.Slots)
                {
                    ApparelLayerDef layer = DefDatabase<ApparelLayerDef>.GetNamedSilentFail(entry.Layer);
                    if (layer == null)
                        continue;
                    var key = new GlamourSlot(layer, entry.Coverage);
                    rowSlots.Add(GetSlot(key));
                    placed.Add(key);
                }
                if (rowSlots.Count != 0)
                    slotRows.Add((row.Group, rowSlots.ToArray()));
            }
            foreach (Slot[] extra in byKey.Values.Where(slot => !placed.Contains(slot.Key))
                         .OrderBy(slot => slot.Key.Layer.drawOrder).ThenBy(slot => slot.Key.Layer.defName, StringComparer.Ordinal)
                         .Chunk(3))
                slotRows.Add((2, extra));

            if (previous.HasValue && byKey.TryGetValue(previous.Value, out Slot existing))
                activeSlot = existing;
            else
                activeSlot = byKey.Values.FirstOrDefault(slot => slot.Key.Code == "1A")
                    ?? byKey.Values.FirstOrDefault(slot => slot.Looks.Count > 0)
                    ?? byKey.Values.FirstOrDefault();
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (Find.UIRoot is UIRoot_Play play)
                FollowSelection(play.mapUI?.selector);
            if (!CanEditPawn)
            {
                Close();
                return;
            }
            if (Pawn.apparel != null && !lastWorn.SequenceEqual(Pawn.apparel.WornApparel))
                RebuildSlots();

            float wardrobeWidth = (inRect.width - Gap) * 0.64f;
            float previewWidth = (wardrobeWidth - Gap) * 0.45f;
            bool inlineToolbar = inRect.width >= 730f;
            float toolbarX = inlineToolbar ? previewWidth + Gap : 0f;
            float toolbarWidth = inRect.width - toolbarX - (inlineToolbar ? 28f : 0f);
            float titleWidth = inlineToolbar ? toolbarX - Gap : inRect.width - 28f;
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, titleWidth, 34f),
                "Anneli.Glamour.Title".Translate(Pawn.LabelShortCap).Truncate(titleWidth));
            Text.Font = GameFont.Small;
            float buttonWidth = inlineToolbar
                ? (wardrobeWidth - toolbarX - 3f * ControlGap) / 4f
                : Mathf.Clamp((toolbarWidth - 4f * ControlGap) * 0.18f, 1f, 73f);
            DrawPresetToolbar(new Rect(toolbarX, inlineToolbar ? 2f : 35f, toolbarWidth, 27f), buttonWidth);

            float bodyY = inlineToolbar ? 41f : 70f;
            float bodyHeight = Mathf.Max(0f, inRect.height - bodyY);
            if (bodyHeight > 0f)
            {
                DrawWardrobe(new Rect(0f, bodyY, wardrobeWidth, bodyHeight), previewWidth);
                DrawLookPicker(new Rect(wardrobeWidth + Gap, bodyY, inRect.width - wardrobeWidth - Gap, bodyHeight));
            }
        }

        private void DrawPresetToolbar(Rect rect, float width)
        {
            float step = width + ControlGap;
            if (Widgets.ButtonText(new Rect(rect.x, rect.y, width, rect.height), "Anneli.Glamour.Copy".Translate()))
                CopyOutfit();
            if (Widgets.ButtonText(new Rect(rect.x + step, rect.y, width, rect.height), "Anneli.Glamour.Paste".Translate(),
                    active: clipboard != null))
                ApplyPreset(clipboard);
            if (Widgets.ButtonText(new Rect(rect.x + 2f * step, rect.y, width, rect.height), "Anneli.Glamour.Export".Translate()))
                ExportOutfit();
            if (Widgets.ButtonText(new Rect(rect.x + 3f * step, rect.y, width, rect.height), "Anneli.Glamour.Import".Translate()))
                ChoosePreset();

            float statusX = rect.x + 3f * step + width + Gap;
            var status = new Rect(statusX, rect.y + 2f, rect.xMax - statusX, rect.height);
            if (status.width <= 0f)
                return;
            TaggedString copied = clipboard == null
                ? "Anneli.Glamour.ClipboardEmpty".Translate()
                : "Anneli.Glamour.ClipboardSource".Translate(clipboard.Source);
            Widgets.Label(status, copied.Truncate(status.width));
            TooltipHandler.TipRegion(status, copied);
        }

        private void CopyOutfit()
        {
            clipboard = CaptureOutfit(includeWornApparel: !glamour.HideEquippedApparel) ?? clipboard;
        }

        private void ExportOutfit()
        {
            GlamourPreset preset = CaptureOutfit(includeWornApparel: true);
            if (preset != null)
                Find.WindowStack.Add(new GlamourExportDialog(preset));
        }

        private GlamourPreset CaptureOutfit(bool includeWornApparel)
        {
            if (!CanEditPawn)
                return null;

            CommitPendingColor();
            if (!includeWornApparel)
                return glamour.CapturePreset();

            GlamourPreset preset = glamour.CaptureAllApparel(out int skipped);
            if (preset.Looks.Count == 0 && skipped == 0)
                preset = glamour.CapturePreset();
            else if (preset.Looks.Count == 0)
            {
                Messages.Message("Anneli.Glamour.NoApparelToSave".Translate(), MessageTypeDefOf.RejectInput,
                    historical: false);
                return null;
            }

            if (skipped > 0)
                Messages.Message("Anneli.Glamour.ApparelSkipped".Translate(skipped), MessageTypeDefOf.NeutralEvent,
                    historical: false);
            return preset;
        }

        private void ChoosePreset()
        {
            try
            {
                string folder = GlamourPresetFiles.Folder;
                var choices = new List<FloatMenuOption>();
                if (Directory.Exists(folder))
                {
                    foreach (string path in Directory.EnumerateFiles(folder, "*.xml").OrderBy(Path.GetFileName,
                                 StringComparer.CurrentCultureIgnoreCase))
                    {
                        choices.Add(new FloatMenuOption(Path.GetFileNameWithoutExtension(path), () => ImportPreset(path),
                            extraPartWidth: PresetDeleteWidth, extraPartOnGUI: rect => DrawDeletePreset(rect, folder, path))
                        {
                            extraPartRightJustified = true
                        });
                    }
                }

                if (choices.Count > 0)
                    Find.WindowStack.Add(new FloatMenu(choices, "Anneli.Glamour.ImportTitle".Translate(), false));
                else
                    Messages.Message("Anneli.Glamour.NoPresets".Translate(), MessageTypeDefOf.RejectInput, historical: false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                ShowPresetError(exception);
            }
        }

        private static bool DrawDeletePreset(Rect rect, string folder, string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            TooltipHandler.TipRegion(rect, "Anneli.Glamour.DeletePreset".Translate(name));
            if (!Widgets.ButtonImage(rect.ContractedBy(3f), TexButton.Delete))
                return false;

            try
            {
                GlamourPresetFiles.Delete(folder, Path.GetFileName(path));
                Messages.Message("Anneli.Glamour.PresetDeleted".Translate(name), MessageTypeDefOf.PositiveEvent, historical: false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                ShowPresetError(exception);
            }
            return true;
        }

        private void ImportPreset(string path)
        {
            try
            {
                ApplyPreset(GlamourPresetFiles.Load(path));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or XmlException or InvalidDataException)
            {
                ShowPresetError(exception);
            }
        }

        private void ApplyPreset(GlamourPreset preset)
        {
            if (!CanEditPawn)
                return;
            if (!glamour.TryApplyPreset(preset, out int skipped))
            {
                Messages.Message("Anneli.Glamour.PresetUnavailable".Translate(), MessageTypeDefOf.RejectInput, historical: false);
                return;
            }
            colorPending = false;
            InitializeColorFields();
            TaggedString applied = skipped == 0
                ? "Anneli.Glamour.PresetApplied".Translate(Pawn.LabelShortCap)
                : "Anneli.Glamour.PresetPartiallyApplied".Translate(Pawn.LabelShortCap, skipped);
            Messages.Message(applied, Pawn, MessageTypeDefOf.PositiveEvent, historical: false);
        }

        private static void ShowPresetError(Exception exception)
        {
            Messages.Message("Anneli.Glamour.PresetIoError".Translate(exception.Message), MessageTypeDefOf.RejectInput, historical: false);
        }

        private GearDisplay CurrentGearDisplay => glamour.HideEquippedApparel ? GearDisplay.Glamour
            : glamour.SelectedLooks.Count != 0 ? GearDisplay.Both : GearDisplay.Equipped;

        private static string GearDisplayLabel(GearDisplay mode) => ("Anneli.Glamour.GearDisplay." + mode).Translate();

        private void DrawEquipmentControl(Rect rect)
        {
            GearDisplay current = CurrentGearDisplay;
            float width = Mathf.Min(225f, rect.width);
            Rect button = new Rect(rect.center.x - width / 2f, rect.y, width, rect.height);
            if (Widgets.ButtonText(button, GearDisplayLabel(current).Truncate(width - 14f) + " ▾"))
            {
                var options = new List<FloatMenuOption>();
                foreach (GearDisplay mode in Enum.GetValues<GearDisplay>())
                {
                    options.Add(FloatMenuOption.CheckboxLabeled(GearDisplayLabel(mode), () =>
                    {
                        if (CanEditPawn)
                            SetGearDisplay(mode);
                    }, mode == current));
                    if (mode == GearDisplay.Equipped)
                        options[options.Count - 1].tooltip = new TipSignal("Anneli.Glamour.GearDisplay.EquippedTip".Translate());
                }
                Find.WindowStack.Add(new FloatMenu(options));
            }
            TooltipHandler.TipRegion(button, "Anneli.Glamour.GearDisplayTip".Translate());
        }

        private void SetGearDisplay(GearDisplay mode)
        {
            if (mode == CurrentGearDisplay)
                return;

            CommitPendingColor();
            if (mode == GearDisplay.Equipped)
                glamour.UseEquippedGear();
            else
                glamour.SetHideEquipped(mode == GearDisplay.Glamour);
        }

        private void DrawWardrobe(Rect rect, float previewWidth)
        {
            Rect portrait = new Rect(rect.x, rect.y, previewWidth, rect.height);
            Widgets.DrawMenuSection(portrait);
            DrawPortrait(portrait.ContractedBy(Gap));

            Rect inventory = new Rect(portrait.xMax + Gap, rect.y, rect.width - previewWidth - Gap, rect.height);
            Widgets.DrawMenuSection(inventory);
            Rect gear = inventory.ContractedBy(Gap);
            if (gear.height <= 0f || slotRows.Count == 0)
                return;

            int groupTransitions = 0;
            for (int i = 1; i < slotRows.Count; i++)
                if (slotRows[i].Group != slotRows[i - 1].Group)
                    groupTransitions++;
            var (slotHeight, viewWidth, viewHeight) = SlotGridSize(gear, slotRows.Count, groupTransitions);
            float slotWidth = (viewWidth - 2 * Gap) / 3f;
            if (slotWidth < 16f)
                return;

            bool scrollable = viewHeight > gear.height;
            wardrobeScroll.y = Mathf.Clamp(wardrobeScroll.y, 0f, viewHeight - gear.height);
            Widgets.BeginScrollView(gear, ref wardrobeScroll, new Rect(0f, 0f, viewWidth, viewHeight), scrollable);
            float y = 0f;
            int lastGroup = slotRows[0].Group;
            foreach (var row in slotRows)
            {
                if (row.Group != lastGroup)
                    y += GroupGap;
                lastGroup = row.Group;
                if (y + slotHeight >= wardrobeScroll.y && y <= wardrobeScroll.y + gear.height)
                {
                    float x = (viewWidth - row.Slots.Length * slotWidth - (row.Slots.Length - 1) * Gap) / 2f;
                    foreach (Slot slot in row.Slots)
                    {
                        DrawSlot(new Rect(x, y, slotWidth, slotHeight), slot);
                        x += slotWidth + Gap;
                    }
                }
                y += slotHeight + Gap;
            }
            Widgets.EndScrollView();
        }

        internal static (float SlotHeight, float ViewWidth, float ViewHeight) SlotGridSize(Rect available, int rows, int groupTransitions)
        {
            float gaps = (rows - 1) * Gap + groupTransitions * GroupGap;
            float minHeight = rows * MinimumSlotHeight + gaps;
            float height = Mathf.Max(available.height, minHeight);
            float width = available.width - (minHeight > available.height ? Scrollbar : 0f);
            return ((height - gaps) / rows, width, height);
        }

        private void DrawSlot(Rect rect, Slot slot)
        {
            Look selected = SelectedLook(slot);
            Widgets.DrawMenuSection(rect);
            if (selected != null)
                Widgets.DrawBoxSolid(rect.ContractedBy(1f), OccupiedSlotColor);
            if (slot == activeSlot)
                Widgets.DrawHighlightSelected(rect);
            Widgets.DrawHighlightIfMouseover(rect);

            Apparel worn = slot.Worn.FirstOrDefault();
            const float labelPadding = 4f;
            const float iconAndLabelPadding = 8f;
            const float preferredLabelWidth = 66f;
            bool compact = rect.width < 88f;
            float iconSize = compact ? 17f
                : Mathf.Clamp(rect.width - preferredLabelWidth - iconAndLabelPadding - labelPadding, 31f, 42f);
            Rect icon = new Rect(rect.x + 4f, compact ? rect.y + 3f : rect.center.y - iconSize / 2f, iconSize, iconSize);
            if (selected != null)
                Widgets.ThingIcon(icon, selected.Apparel, color: glamour.TintForLook(selected.Plan.defName));
            else if (worn != null)
            {
                Color before = GUI.color;
                if (glamour.HideEquippedApparel)
                    GUI.color = new Color(before.r, before.g, before.b, before.a * 0.4f);
                Widgets.ThingIcon(icon, worn);
                GUI.color = before;
            }

            Text.Font = GameFont.Tiny;
            float lineHeight = Text.LineHeight;
            float titleOffset = compact ? 24f : 5f;
            float titleWidth = Mathf.Max(0f, rect.width - titleOffset - 5f);
            string title = slot.Key.TileLabel;
            float titleY = rect.y + 4f;
            if (titleWidth > 0f)
            {
                if (slot.Key.Code != null && Text.CalcSize(title).x > titleWidth && compact)
                    title = slot.Key.Code;
                TextAnchor anchor = Text.Anchor;
                if (!compact)
                    Text.Anchor = TextAnchor.UpperCenter;
                Widgets.Label(new Rect(rect.x + titleOffset, titleY, titleWidth, lineHeight), title.Truncate(titleWidth));
                Text.Anchor = anchor;
            }
            string label = selected?.Apparel.LabelCap.ToString() ?? (worn == null ? "Anneli.Glamour.EmptySlot".Translate().ToString()
                : glamour.HideEquippedApparel ? "Anneli.Glamour.Hidden".Translate().ToString() : WornApparelName(worn));
            float labelOffset = compact ? labelPadding : iconSize + iconAndLabelPadding;
            float labelWidth = Mathf.Max(0f, rect.width - labelOffset - labelPadding);
            float labelY = Mathf.Max(titleY + lineHeight + 1f, compact ? icon.yMax + 2f : titleY);
            float labelHeight = Mathf.Min(3f * lineHeight + 1f, rect.yMax - labelY - 3f);
            if (labelWidth > 0f && labelHeight >= lineHeight)
            {
                bool wrap = Text.WordWrap;
                Text.WordWrap = true;
                Widgets.Label(new Rect(rect.x + labelOffset, labelY, labelWidth, labelHeight),
                    label.TruncateHeight(labelWidth, labelHeight));
                Text.WordWrap = wrap;
            }
            Text.Font = GameFont.Small;

            var tooltips = new List<string> { slot.Key.FullLabel };
            foreach (Look look in slot.Looks)
                if (glamour.SelectedLooks.Contains(look.Plan.defName))
                    tooltips.Add(look.Apparel.LabelCap);
            if (slot.Worn.Count > 0)
                tooltips.Add("Anneli.Glamour.Equipped".Translate(string.Join(", ", slot.Worn.Select(WornApparelName))));
            TooltipHandler.TipRegion(rect, string.Join("\n", tooltips));
            if (Widgets.ButtonInvisible(rect) && activeSlot != slot)
                SelectSlot(slot);
        }

        internal static string WornApparelName(Apparel apparel)
        {
            string styleLabel = apparel.StyleDef?.overrideLabel;
            return styleLabel.NullOrEmpty() ? apparel.def.LabelCap.ToString() : styleLabel.CapitalizeFirst(apparel.def);
        }

        private void SelectSlot(Slot slot)
        {
            CommitPendingColor();
            activeSlot = slot;
            search = "";
            catalogScroll = Vector2.zero;
        }

        private Look SelectedLook(Slot slot)
        {
            return slot?.Looks.FirstOrDefault(look => glamour.SelectedLooks.Contains(look.Plan.defName));
        }

        private void DrawLookPicker(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            Rect inner = rect.ContractedBy(Gap);
            if (activeSlot == null)
            {
                Widgets.Label(inner, "Anneli.Glamour.NoLooks".Translate());
                return;
            }

            bool hasLooks = activeSlot.Looks.Count != 0;
            TaggedString searchLabel = "Anneli.Glamour.Search".Translate();
            float searchWidth = Mathf.Min(150f, inner.width * 0.42f);
            float searchLabelWidth = Mathf.Min(Text.CalcSize(searchLabel).x + 2f, inner.width * 0.18f);
            var searchBox = new Rect(inner.xMax - ColorControlsInset - searchWidth, inner.y, searchWidth, 25f);
            var searchCaption = new Rect(searchBox.x - ControlGap - searchLabelWidth, inner.y, searchLabelWidth, searchBox.height);
            float titleWidth = hasLooks ? Mathf.Max(0f, searchCaption.x - inner.x - Gap) : inner.width;
            Widgets.Label(new Rect(inner.x, inner.y + 2f, titleWidth, 26f), activeSlot.Key.FullLabel.Truncate(titleWidth));
            float pickerTop = 130f;
            Look selected = SelectedLook(activeSlot);
            DrawColorControls(new Rect(inner.x, inner.y + 30f, inner.width, 94f),
                selected?.Apparel ?? activeSlot.Worn.FirstOrDefault()?.def);
            if (!hasLooks)
            {
                Widgets.Label(new Rect(inner.x, inner.y + pickerTop, inner.width, 40f), "Anneli.Glamour.NoSlotLooks".Translate());
                return;
            }

            TextAnchor previousAnchor = Text.Anchor;
            Text.Anchor = TextAnchor.MiddleRight;
            Widgets.Label(searchCaption, searchLabel.Truncate(searchLabelWidth));
            Text.Anchor = previousAnchor;
            string nextSearch = Widgets.TextField(searchBox, search);
            if (nextSearch != search)
            {
                search = nextSearch;
                catalogScroll = Vector2.zero;
            }

            if (selected?.HasVariants == true)
            {
                DrawVariantButton(new Rect(inner.x, inner.y + pickerTop, inner.width, 24f), selected);
                pickerTop += 24f + ControlGap;
            }

            Rect grid = new Rect(inner.x, inner.y + pickerTop, inner.width, Mathf.Max(0f, inner.height - pickerTop));
            if (grid.height <= 0f || grid.width <= Scrollbar + Gap)
                return;
            string query = search.Trim();
            List<Look> entries = activeSlot.Looks.Where(look => MatchesSearch(look, query)).ToList();
            if (entries.Count == 0)
            {
                Widgets.Label(grid, "Anneli.Glamour.NoLooks".Translate());
                return;
            }

            float viewWidth = grid.width - Scrollbar;
            int columns = Mathf.Max(1, Mathf.FloorToInt((viewWidth + Gap) / 104f));
            float width = (viewWidth - Gap * (columns - 1)) / columns;
            int rows = (entries.Count + columns - 1) / columns;
            Widgets.BeginScrollView(grid, ref catalogScroll, new Rect(0f, 0f, viewWidth, rows * (TileHeight + Gap) - Gap));
            int first = Mathf.Max(0, Mathf.FloorToInt(catalogScroll.y / (TileHeight + Gap))) * columns;
            for (int i = first; i < entries.Count; i++)
            {
                float y = (i / columns) * (TileHeight + Gap);
                if (y > catalogScroll.y + grid.height)
                    break;
                DrawLook(new Rect((i % columns) * (width + Gap), y, width, TileHeight), entries[i]);
            }
            Widgets.EndScrollView();
        }

        private static bool MatchesSearch(Look look, string query)
        {
            return query.Length == 0
                || look.Apparel.label.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0
                || look.Plan.defName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                || (look.Plan.modContentPack?.Name?.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) ?? -1) >= 0;
        }

        private void DrawVariantButton(Rect rect, Look look)
        {
            float width = Mathf.Min(145f, rect.width);
            var button = new Rect(rect.xMax - width, rect.y, width, rect.height);
            TooltipHandler.TipRegion(button, "Anneli.Glamour.RerollVariantTip".Translate());
            if (!Widgets.ButtonText(button, "Anneli.Glamour.RerollVariant".Translate()))
                return;

            CommitPendingColor();
            if (!glamour.TryRerollVariant(look.Plan))
                Messages.Message("Anneli.Glamour.RerollVariantFailed".Translate(), MessageTypeDefOf.RejectInput, historical: false);
        }

        private void DrawLook(Rect rect, Look look)
        {
            Widgets.DrawMenuSection(rect);
            bool selected = glamour.SelectedLooks.Contains(look.Plan.defName);
            if (selected)
                Widgets.DrawHighlightSelected(rect);
            Widgets.DrawHighlightIfMouseover(rect);
            float iconSize = Mathf.Min(CatalogIconSize, rect.width - Gap);
            Widgets.ThingIcon(new Rect(rect.center.x - iconSize / 2f, rect.y + 5f, iconSize, iconSize), look.Apparel,
                color: selected ? glamour.TintForLook(look.Plan.defName) : null);

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.UpperCenter;
            float labelTop = CatalogIconSize + 6f;
            Widgets.Label(new Rect(rect.x + 4f, rect.y + labelTop, rect.width - 8f, rect.height - labelTop - 2f), look.Apparel.LabelCap);
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;

            TooltipHandler.TipRegion(rect, look.Apparel.LabelCap);
            if (!Widgets.ButtonInvisible(rect))
                return;

            CommitPendingColor();
            string[] conflicts = glamour.SelectedLooks.Where(name => catalog.TryGetValue(name, out Look existing)
                && CompGlamour.Conflicts(look.Apparel, existing.Apparel, Pawn.RaceProps.body)).ToArray();
            glamour.ToggleLook(look.Plan, conflicts);
        }

        private void InitializeColorFields()
        {
            Color32 current = glamour.PickerColor;
            colors[0] = current.r;
            colors[1] = current.g;
            colors[2] = current.b;
            for (int i = 0; i < colors.Length; i++)
                colorText[i] = colors[i].ToString(CultureInfo.InvariantCulture);
        }

        private Color EditorColor => new Color32((byte)colors[0], (byte)colors[1], (byte)colors[2], 255);

        private Color32 DefaultApparelColor(ThingDef def)
        {
            if (def == null)
                return Color.white;

            if (!defaultApparelColors.TryGetValue(def, out Color32 color))
            {
                color = GlamourRendering.MakeVisualApparel(Pawn, def, null).DrawColor;
                defaultApparelColors[def] = color;
            }

            return color;
        }

        private void DrawColorControls(Rect rect, ThingDef apparel)
        {
            Widgets.DrawMenuSection(rect);
            Rect controls = rect.ContractedBy(ColorControlsInset);
            bool currentDefault = glamour.UseDefaultColor && !colorPending;
            Color32 defaultColor = DefaultApparelColor(apparel);
            string rgb = FormattableString.Invariant($"({defaultColor.r},{defaultColor.g},{defaultColor.b})");
            float rgbWidth = Mathf.Min(Text.CalcSize("(255,255,255)").x + 2f, controls.width / 2f);
            Rect rgbRect = new Rect(controls.xMax - rgbWidth, controls.y, rgbWidth, 22f);
            TextAnchor previousAnchor = Text.Anchor;
            Text.Anchor = TextAnchor.UpperRight;
            Widgets.Label(rgbRect, rgb);
            Text.Anchor = previousAnchor;

            TaggedString defaultLabel = "Anneli.Glamour.DefaultColor".Translate();
            float defaultWidth = Mathf.Min(Text.CalcSize(defaultLabel).x + 28f, rgbRect.x - controls.x - ControlGap);
            Rect defaultRect = new Rect(rgbRect.x - ControlGap - defaultWidth, controls.y, defaultWidth, 22f);
            float leftWidth = defaultRect.x - controls.x;
            if (leftWidth >= 18f)
            {
                var swatch = new Rect(controls.x, controls.y + 2f, 16f, 16f);
                Widgets.DrawBoxSolid(swatch, currentDefault ? (Color)defaultColor : EditorColor);
                Widgets.DrawBox(swatch);
                float headingWidth = leftWidth - 26f;
                if (headingWidth > 0f)
                    Widgets.Label(new Rect(controls.x + 22f, controls.y, headingWidth, 22f),
                        "Anneli.Glamour.Color".Translate().Truncate(headingWidth));
            }

            bool useDefault = currentDefault;
            if (defaultWidth >= 24f)
                Widgets.CheckboxLabeled(defaultRect, defaultLabel.Truncate(Mathf.Max(0f, defaultWidth - 26f)),
                    ref useDefault, paintable: false);
            TooltipHandler.TipRegion(defaultRect, "Anneli.Glamour.DefaultColorTip".Translate());
            if (useDefault != currentDefault)
                ApplyEditorColor(useDefault);

            bool typed = false;
            const float numberWidth = 38f;
            for (int i = 0; i < colors.Length; i++)
            {
                float y = controls.y + 23f + i * 20f;
                Widgets.Label(new Rect(controls.x, y, 16f, 19f), ColorLabels[i]);
                float sliderWidth = Mathf.Max(1f, controls.width - numberWidth - 24f);
                var slider = new Rect(controls.x + 18f, y + 1f, sliderWidth, 17f);
                int slid = Mathf.RoundToInt(Widgets.HorizontalSlider(slider, colors[i], 0f, 255f, roundTo: 1f));
                if (slid != colors[i])
                {
                    colors[i] = slid;
                    colorText[i] = slid.ToString(CultureInfo.InvariantCulture);
                    colorPending = true;
                }

                int before = colors[i];
                Widgets.TextFieldNumeric(new Rect(controls.xMax - numberWidth, y, numberWidth, 19f),
                    ref colors[i], ref colorText[i], 0, 255);
                typed |= before != colors[i];
            }
            // Avoid rebuilding the pawn's graphics for every color visited in a slider drag.
            if (typed)
                colorPending = true;
            if (typed || Event.current.rawType == EventType.MouseUp)
                CommitPendingColor();
        }

        private void CommitPendingColor()
        {
            if (colorPending && activeSlot != null && CanEditPawn)
                ApplyEditorColor(false);
        }

        private void ApplyEditorColor(bool useDefault)
        {
            Look look = SelectedLook(activeSlot);
            glamour.SetPickerColor(EditorColor, useDefault, look?.Plan.defName, look?.Apparel);
            colorPending = false;
        }

        public override void PostClose()
        {
            CommitPendingColor();
            base.PostClose();
        }

        private void DrawPortrait(Rect rect)
        {
            float zoomY = rect.yMax - 2f * PreviewButtonHeight - ControlGap;
            float imageSpace = zoomY - ControlGap - rect.y;
            float height = Mathf.Min(imageSpace, rect.width * 1.85f);
            Rect equipment = new Rect(rect.x, rect.yMax - PreviewButtonHeight, rect.width, PreviewButtonHeight);
            if (rect.width < 40f || height < 32f)
            {
                if (rect.height >= PreviewButtonHeight)
                    DrawEquipmentControl(equipment);
                return;
            }

            var image = new Rect(rect.x, rect.y + (imageSpace - height) / 2f, rect.width, height);
            var portrait = PortraitsCache.Get(Pawn, image.size, facing, cameraOffset: PortraitCameraOffset,
                cameraZoom: portraitZoom, renderHeadgear: true, renderClothes: true);
            if (portrait != null)
                GUI.DrawTexture(image, portrait);

            float zoomWidth = Mathf.Min(33f, rect.width * 0.24f);
            float rotateWidth = Mathf.Min(94f, rect.width - 2f * (zoomWidth + ControlGap));
            Rect rotate = new Rect(rect.center.x - rotateWidth / 2f, zoomY, rotateWidth, PreviewButtonHeight);
            Rect zoomOut = new Rect(rotate.x - ControlGap - zoomWidth, zoomY, zoomWidth, PreviewButtonHeight);
            Rect zoomIn = new Rect(rotate.xMax + ControlGap, zoomY, zoomWidth, PreviewButtonHeight);
            if (Widgets.ButtonText(rotate,
                    "Anneli.Glamour.Rotate".Translate()))
                facing = facing.Rotated(RotationDirection.Clockwise);
            if (Widgets.ButtonText(zoomOut, "−", active: portraitZoom > MinimumZoom))
                portraitZoom = Mathf.Max(MinimumZoom, portraitZoom - ZoomStep);
            if (Widgets.ButtonText(zoomIn, "+", active: portraitZoom < MaximumZoom))
                portraitZoom = Mathf.Min(MaximumZoom, portraitZoom + ZoomStep);
            TooltipHandler.TipRegion(zoomOut, "Anneli.Glamour.ZoomOut".Translate());
            TooltipHandler.TipRegion(zoomIn, "Anneli.Glamour.ZoomIn".Translate());
            DrawEquipmentControl(equipment);
        }
    }
}

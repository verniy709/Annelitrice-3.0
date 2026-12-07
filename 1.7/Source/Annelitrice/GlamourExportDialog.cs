using System;
using System.IO;
using RimWorld;
using UnityEngine;
using Verse;

namespace Annelitrice
{
    internal sealed class GlamourExportDialog : Window
    {
        private readonly GlamourPreset preset;
        private string name;
        private bool focusName = true;

        public override Vector2 InitialSize => new Vector2(Mathf.Min(440f, UI.screenWidth - 16f), 149f);

        internal GlamourExportDialog(GlamourPreset preset)
        {
            this.preset = preset;
            name = GlamourPresetFiles.SuggestedName(preset.Source);
            doCloseX = true;
            closeOnAccept = false;
            absorbInputAroundWindow = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, inRect.width - 26f, 29f), "Anneli.Glamour.ExportTitle".Translate());
            Text.Font = GameFont.Small;

            const string field = "AnnelitriceGlamourPresetName";
            GUI.SetNextControlName(field);
            name = Widgets.TextField(new Rect(0f, 32f, inRect.width, 28f), name, GlamourPresetFiles.MaxNameLength);
            if (focusName)
            {
                GUI.FocusControl(field);
                focusName = false;
            }

            bool enter = Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Return;
            if (Widgets.ButtonText(new Rect(inRect.width - 112f, inRect.height - 29f, 112f, 29f),
                    "Anneli.Glamour.Export".Translate()) || enter)
            {
                if (enter)
                    Event.current.Use();
                Save();
            }
        }

        private void Save()
        {
            try
            {
                string saved = GlamourPresetFiles.Save(GlamourPresetFiles.Folder, name.Trim(), preset);
                Messages.Message("Anneli.Glamour.Exported".Translate(saved), MessageTypeDefOf.PositiveEvent, historical: false);
                Close();
            }
            catch (ArgumentException)
            {
                Messages.Message("Anneli.Glamour.InvalidPresetName".Translate(), MessageTypeDefOf.RejectInput, historical: false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Messages.Message("Anneli.Glamour.PresetIoError".Translate(exception.Message), MessageTypeDefOf.RejectInput, historical: false);
            }
        }
    }
}

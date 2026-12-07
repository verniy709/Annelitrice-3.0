using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using UnityEngine;
using Verse;

namespace Annelitrice
{
    internal sealed class GlamourPreset
    {
        internal readonly record struct Look(string DefName, Color? Tint, int? VariantSeed);

        internal string Source { get; }
        internal IReadOnlyList<Look> Looks { get; }
        internal bool HideEquipped { get; }
        internal Color PickerColor { get; }
        internal bool UseDefaultColor { get; }

        internal GlamourPreset(string source, IEnumerable<Look> looks, bool hideEquipped, Color pickerColor, bool useDefaultColor)
        {
            Source = source;
            Looks = Array.AsReadOnly(looks.ToArray());
            HideEquipped = hideEquipped;
            PickerColor = pickerColor;
            UseDefaultColor = useDefaultColor;
        }
    }

    internal static class GlamourPresetFiles
    {
        private const string RootName = "AnnelitriceGlamour";
        private const string Version = "1";
        internal const int MaxNameLength = 64;
        internal static string Folder => Path.Combine(GenFilePaths.ConfigFolderPath, "Annelitrice", "Glamour");

        internal static string SuggestedName(string name)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            string safe = new string(name.Take(MaxNameLength).Select(c => invalid.Contains(c) ? '_' : c).ToArray());
            return safe.Trim().TrimEnd('.');
        }

        internal static void ValidateName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > MaxNameLength || name.EndsWith(".", StringComparison.Ordinal)
                || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new ArgumentException("Invalid preset file name.", nameof(name));
        }

        internal static string Save(string folder, string name, GlamourPreset preset)
        {
            ValidateName(name);
            var document = new XDocument(new XElement(RootName,
                new XAttribute("version", Version),
                new XAttribute("source", preset.Source),
                new XAttribute("hideEquipped", preset.HideEquipped),
                new XAttribute("defaultColor", preset.UseDefaultColor),
                new XAttribute("rgb", FormatColor(preset.PickerColor)),
                new XElement("Looks", preset.Looks.Select(look => new XElement("Look",
                    new XAttribute("def", look.DefName),
                    look.Tint.HasValue ? new XAttribute("rgb", FormatColor(look.Tint.Value)) : null,
                    look.VariantSeed.HasValue ? new XAttribute("variantSeed", look.VariantSeed.Value) : null)))));

            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, name + ".xml");
            for (int suffix = 2; File.Exists(path); suffix++)
                path = Path.Combine(folder, name + " (" + suffix.ToString(CultureInfo.InvariantCulture) + ").xml");
            string temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew))
                    document.Save(stream);
                File.Move(temp, path);
                return Path.GetFileNameWithoutExtension(path);
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
        }

        internal static GlamourPreset Load(string path)
        {
#pragma warning disable CA1416 // The Windows game reference marks these portable XML APIs as Windows-only.
            using var reader = XmlReader.Create(path, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                MaxCharactersInDocument = 128 * 1024
            });
#pragma warning restore CA1416
            XElement root = XDocument.Load(reader).Root;
            XElement looks = root?.Element("Looks");
            if (root == null || root.Name != RootName || (string)root.Attribute("version") != Version || looks == null
                || !bool.TryParse((string)root.Attribute("hideEquipped"), out bool hideEquipped)
                || !bool.TryParse((string)root.Attribute("defaultColor"), out bool useDefaultColor))
                throw new InvalidDataException("Unrecognized Glamour preset format.");

            var names = new HashSet<string>(StringComparer.Ordinal);
            var entries = new List<GlamourPreset.Look>();
            foreach (XElement element in looks.Elements())
            {
                string name = (string)element.Attribute("def");
                if (element.Name != "Look" || string.IsNullOrWhiteSpace(name) || !names.Add(name))
                    throw new InvalidDataException("Invalid look entry in Glamour preset.");
                string rgb = (string)element.Attribute("rgb");
                string seed = (string)element.Attribute("variantSeed");
                int? variantSeed = null;
                if (seed != null)
                {
                    if (!int.TryParse(seed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
                        throw new InvalidDataException("Invalid variant seed in Glamour preset.");
                    variantSeed = parsed;
                }
                entries.Add(new GlamourPreset.Look(name, rgb == null ? null : ParseColor(rgb), variantSeed));
            }

            return new GlamourPreset((string)root.Attribute("source") ?? Path.GetFileNameWithoutExtension(path),
                entries, hideEquipped, ParseColor((string)root.Attribute("rgb")), useDefaultColor);
        }

        internal static void Delete(string folder, string fileName)
        {
            if (Path.GetFileName(fileName) != fileName || !string.Equals(Path.GetExtension(fileName), ".xml", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Invalid Glamour preset file name.");

            File.Delete(Path.Combine(folder, fileName));
        }

        private static string FormatColor(Color color)
        {
            Color32 rgb = color;
            return ((rgb.r << 16) | (rgb.g << 8) | rgb.b).ToString("X6", CultureInfo.InvariantCulture);
        }

        private static Color ParseColor(string color)
        {
            if (color?.Length != 6 || !int.TryParse(color, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb))
                throw new InvalidDataException("A preset color is invalid.");
            return new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, byte.MaxValue);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using System.IO;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace ThingsExplorer
{
    [StaticConstructorOnStartup]
    public static class Init
    {
        static Init()
        {
            try
            {
                var harmony = new Harmony("Averrin.ThingsExplorer");
                harmony.PatchAll();
                // Ensure main button visibility matches settings on startup
                ThingsExplorerMod.ApplyMainButtonVisibility();
            }
            catch (Exception ex)
            {
                Log.Error("[ThingsExplorer] init failed: " + ex);
            }
        }
    }

    public class ThingsExplorerSettings : ModSettings
    {
        public bool showMainButton = true;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref showMainButton, "showMainButton", true);
        }
    }

    public class ThingsExplorerMod : Mod
    {
        public static ThingsExplorerSettings Settings { get; private set; }

        public ThingsExplorerMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<ThingsExplorerSettings>();
            ApplyMainButtonVisibility();
        }

        public override string SettingsCategory()
        {
            return "Things Explorer";
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            float line = 0f;
            float lineH = 28f;
            float gap = 6f;

            Rect cbRect = new Rect(inRect.x, inRect.y + line, inRect.width, lineH);
            bool prev = Settings.showMainButton;
            Widgets.CheckboxLabeled(cbRect, "Show bottom bar button", ref Settings.showMainButton);
            if (Settings.showMainButton != prev)
            {
                ApplyMainButtonVisibility();
            }
            line += lineH + gap;

            Rect btnRect = new Rect(inRect.x, inRect.y + line, 220f, 28f);
            if (Widgets.ButtonText(btnRect, "Open Things Explorer"))
            {
                try
                {
                    // Open only if not already opened
                    if (!IsExplorerOpen())
                    {
                        Find.WindowStack.Add(new MainTabWindow_ThingsExplorer());
                    }
                }
                catch (Exception ex)
                {
                    Log.Error("[ThingsExplorer] Failed to open window from settings: " + ex.Message);
                }
            }
            line += lineH + gap;

            Rect noteRect = new Rect(inRect.x, inRect.y + line, inRect.width, 40f);
            Widgets.Label(noteRect, "You can always access Things Explorer from here even when the bottom button is hidden.");
        }

        public static void ApplyMainButtonVisibility()
        {
            try
            {
                var def = DefDatabase<MainButtonDef>.GetNamed("ThingsExplorerButton", false);
                if (def != null)
                {
                    def.buttonVisible = Settings?.showMainButton ?? false;
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[ThingsExplorer] Failed to apply main button visibility: " + ex.Message);
            }
        }

        private static bool IsExplorerOpen()
        {
            try
            {
                // Try property if available
                var ws = Find.WindowStack;
                var prop = typeof(WindowStack).GetProperty("Windows", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                var val = prop?.GetValue(ws) as System.Collections.IEnumerable;
                if (val != null)
                {
                    foreach (var w in val)
                    {
                        if (w is MainTabWindow_ThingsExplorer) return true;
                    }
                }
            }
            catch { }
            return false;
        }
    }

    public class MainTabWindow_ThingsExplorer : MainTabWindow
    {
        private Vector2 scrollPos = Vector2.zero;
        private string searchText = string.Empty;
        private List<ModContentPack> modsWithThingDefs;
        private ModContentPack selectedMod;
        private List<Def> cachedDefs = new List<Def>();
        private List<Type> availableDefTypes = new List<Type>();
        private Type selectedDefType = typeof(ThingDef);
        private List<Type> availableThingClasses = new List<Type>();
        private Type selectedThingClass = null;

        public MainTabWindow_ThingsExplorer()
        {
            doCloseX = true;
            forcePause = false;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = true;
            onlyOneOfTypeAllowed = true;
            layer = WindowLayer.GameUI;
            draggable = true;
            resizeable = true;
            optionalTitle = "<b>Things Explorer</b>";
        }

        public override Vector2 InitialSize => new Vector2(900f, 600f);

        public override void PreOpen()
        {
            base.PreOpen();
            EnsureModsList();
            RebuildCache();
        }

        private void EnsureModsList()
        {
            // Build the mods list based on currently selected def type (and ThingClass filter)
            var all = TryGetAllDefs(selectedDefType);
            if (selectedDefType == typeof(ThingDef) && selectedThingClass != null)
            {
                all = all.Cast<ThingDef>().Where(td => td?.thingClass == selectedThingClass);
            }
            var mods = all
                .Where(d => d != null && d.modContentPack != null)
                .Select(d => d.modContentPack)
                .Distinct()
                .OrderBy(m => m.Name)
                .ToList();
            modsWithThingDefs = mods;
            // Default to first mod if not chosen
            if (selectedMod == null && modsWithThingDefs.Count > 0)
            {
                selectedMod = modsWithThingDefs[0];
            }
            if (selectedMod != null && !modsWithThingDefs.Contains(selectedMod)) selectedMod = null;
            EnsureDefTypes();
        }

        private void EnsureDefTypes()
        {
            var candidates = new[]
            {
                typeof(ThingDef), typeof(RecipeDef), typeof(ResearchProjectDef), typeof(GeneDef), typeof(PawnKindDef),
                typeof(HediffDef), typeof(TraitDef), typeof(IncidentDef), typeof(BiomeDef), typeof(TerrainDef),
                typeof(StorytellerDef), typeof(BackstoryDef)
            };
            availableDefTypes.Clear();
            foreach (var t in candidates)
            {
                if (TryGetAllDefs(t).Any()) availableDefTypes.Add(t);
            }
            if (!availableDefTypes.Contains(selectedDefType)) selectedDefType = typeof(ThingDef);
        }

        private static IEnumerable<Def> TryGetAllDefs(Type defType)
        {
            var results = new List<Def>();
            try
            {
                var dd = typeof(DefDatabase<>).MakeGenericType(defType);
                var prop = dd.GetProperty("AllDefs", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (prop != null)
                {
                    var val = prop.GetValue(null) as System.Collections.IEnumerable;
                    if (val != null)
                    {
                        foreach (var item in val) if (item is Def d) results.Add(d);
                    }
                }
                if (results.Count == 0)
                {
                    var propList = dd.GetProperty("AllDefsListForReading", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    if (propList != null)
                    {
                        var val = propList.GetValue(null) as System.Collections.IEnumerable;
                        if (val != null)
                        {
                            foreach (var item in val) if (item is Def d) results.Add(d);
                        }
                    }
                }
            }
            catch { }
            return results;
        }

        private void RebuildCache()
        {
            IEnumerable<Def> all = TryGetAllDefs(selectedDefType);
            if (selectedMod != null) all = all.Where(d => d?.modContentPack == selectedMod);
            // Update ThingClass filter options when viewing ThingDefs
            if (selectedDefType == typeof(ThingDef))
            {
                var thingsByMod = all.Cast<ThingDef>();
                UpdateThingClassOptions(thingsByMod);
                if (selectedThingClass != null)
                {
                    thingsByMod = thingsByMod.Where(td => td?.thingClass == selectedThingClass);
                }
                all = thingsByMod;
            }
            if (!string.IsNullOrWhiteSpace(searchText))
            {
                string term = searchText.Trim();
                all = all.Where(d => (d.label ?? string.Empty).IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 || (d.description ?? string.Empty).IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0);
            }
            cachedDefs = all.Where(d => d != null).OrderBy(d => d.label ?? d.defName).ToList();
        }

        private void UpdateThingClassOptions(IEnumerable<ThingDef> source)
        {
            var set = new HashSet<Type>();
            foreach (var td in source)
            {
                if (td?.thingClass != null) set.Add(td.thingClass);
            }
            availableThingClasses = set.OrderBy(t => t.Name).ToList();
            if (selectedThingClass != null && !availableThingClasses.Contains(selectedThingClass))
            {
                selectedThingClass = null;
            }
        }

        public override void DoWindowContents(Rect inRect)
        {
            float topAreaHeight = 32f;
            Rect topRect = new Rect(inRect.x, inRect.y, inRect.width, topAreaHeight);
            float extraTop = selectedDefType == typeof(ThingDef) ? (topAreaHeight + 6f) : 0f;
            float footerHeight = 18f;
            Rect listRect = new Rect(inRect.x, inRect.y + topAreaHeight + extraTop + 6f, inRect.width, inRect.height - topAreaHeight - extraTop - 6f - footerHeight);

            // Top controls: mod dropdown + def type dropdown + optional ThingClass + search field
            float dropdownWidth = Mathf.Min(320f, inRect.width * 0.4f);
            Rect typeRect = new Rect(topRect.x, topRect.y, Mathf.Min(300f, inRect.width * 0.3f), topAreaHeight);
            string typeLabel = selectedDefType?.Name ?? "Def type";
            if (Widgets.ButtonText(typeRect, typeLabel))
            {
                EnsureDefTypes();
                List<FloatMenuOption> tOpts = new List<FloatMenuOption>();
                foreach (var t in availableDefTypes)
                {
                    var localT = t;
                    tOpts.Add(new FloatMenuOption(localT.Name, () => { selectedDefType = localT; selectedThingClass = null; EnsureModsList(); RebuildCache(); }));
                }
                if (tOpts.Count == 0) tOpts.Add(new FloatMenuOption("No def types", null));
                Find.WindowStack.Add(new FloatMenu(tOpts));
            }

            // Mod dropdown depends on selected def type
            Rect dropdownRect = new Rect(typeRect.xMax + 6f, topRect.y, dropdownWidth, topAreaHeight);
            if (Widgets.ButtonText(dropdownRect, BuildModDropdownLabel()))
            {
                EnsureModsList();
                List<FloatMenuOption> opts = new List<FloatMenuOption>();
                foreach (var mod in modsWithThingDefs)
                {
                    var localMod = mod;
                    int c = CountDefsForMod(localMod);
                    opts.Add(new FloatMenuOption($"{localMod.Name} ({c})", () => { selectedMod = localMod; RebuildCache(); }));
                }
                // All mods as last item
                int totalAll = CountDefsForAllMods();
                opts.Add(new FloatMenuOption($"All mods ({totalAll})", () => { selectedMod = null; RebuildCache(); }));
                if (opts.Count == 0)
                {
                    opts.Add(new FloatMenuOption("No mods with ThingDefs", null));
                }
                Find.WindowStack.Add(new FloatMenu(opts));
            }

            float rightStart = dropdownRect.xMax + 6f;
            Rect searchRect = new Rect(rightStart, topRect.y, inRect.width - (rightStart - topRect.x), topAreaHeight);
            string prev = searchText;
            searchText = Widgets.TextField(searchRect, searchText);
            if (!string.Equals(prev, searchText))
            {
                RebuildCache();
            }

            // Counts label
            // (moved to footer)

            // Second line: ThingClass filter (only for ThingDef)
            if (selectedDefType == typeof(ThingDef))
            {
                Rect classRect = new Rect(topRect.x, topRect.y + topAreaHeight + 6f, Mathf.Min(480f, inRect.width * 0.6f), topAreaHeight);
                string classLabel = selectedThingClass != null ? selectedThingClass.Name : "All thing classes";
                if (Widgets.ButtonText(classRect, classLabel))
                {
                    List<FloatMenuOption> cOpts = new List<FloatMenuOption>();
                    cOpts.Add(new FloatMenuOption("All thing classes", () => { selectedThingClass = null; RebuildCache(); }));
                    foreach (var t in availableThingClasses)
                    {
                        var local = t;
                        cOpts.Add(new FloatMenuOption(local.Name, () => { selectedThingClass = local; RebuildCache(); }));
                    }
                    Find.WindowStack.Add(new FloatMenu(cOpts));
                }
            }

            // List
            float rowHeight = 38f;
            int count = cachedDefs.Count;
            int displayCount = Mathf.Min(count, 500);
            bool isTruncated = count > displayCount;
            float viewHeight = displayCount * rowHeight + (isTruncated ? rowHeight : 0f);
            Rect viewRect = new Rect(0f, 0f, listRect.width - 16f, viewHeight);
            Widgets.BeginScrollView(listRect, ref scrollPos, viewRect);

            float curY = 0f;
            for (int i = 0; i < displayCount; i++)
            {
                var def = cachedDefs[i];
                Rect row = new Rect(0f, curY, viewRect.width, rowHeight);
                if (i % 2 == 0)
                {
                    Widgets.DrawLightHighlight(row);
                }
                if (Mouse.IsOver(row))
                {
                    Widgets.DrawHighlight(row);
                }

                // Icon (best-effort)
                Rect iconRect = new Rect(row.x + 4f, row.y + 4f, 30f, 30f);
                Texture icon = null;
                Color iconColor = Color.white;
                if (def is ThingDef td)
                {
                    icon = td.uiIcon;
                    iconColor = td.graphicData?.color ?? Color.white;
                }
                else
                {
                    var uiIconProp = def.GetType().GetProperty("uiIcon", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                    if (uiIconProp != null) icon = uiIconProp.GetValue(def) as Texture;
                }
                if (icon != null)
                {
                    GUI.color = iconColor;
                    Widgets.DrawTextureFitted(iconRect, icon, 1f);
                    GUI.color = Color.white;
                }

                // Optional dev XML button
                float rightPad = 0f;
                if (Prefs.DevMode)
                {
                    bool hasExternal = UiHelpers.IsExternalXmlViewerLoaded();
                    Rect xmlBtn = new Rect(row.xMax - 56f, row.y + 4f, 52f, rowHeight - 8f);
                    if (Widgets.ButtonText(xmlBtn, "XML"))
                    {
                        UiHelpers.TryShowDefXmlInternal(def);
                    }
                    rightPad = row.xMax - xmlBtn.x;
                    if (hasExternal)
                    {
                        Rect extBtn = new Rect(xmlBtn.x - 56f, row.y + 4f, 52f, rowHeight - 8f);
                        if (Widgets.ButtonText(extBtn, "Def"))
                        {
                            if (!UiHelpers.TryShowDefXmlExternal(def))
                            {
                                Messages.Message("External viewer unavailable", MessageTypeDefOf.RejectInput, false);
                            }
                        }
                        rightPad = row.xMax - extBtn.x;
                    }
                }

                // Label centered vertically, left aligned
                Rect labelRect = new Rect(iconRect.xMax + 6f, row.y, row.width - iconRect.width - 10f - rightPad, row.height);
                var prevAnchor = Text.Anchor;
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(labelRect, def.LabelCap);
                Text.Anchor = prevAnchor;

                // Click to open info card
                // Prevent click-through on dev XML button area
                Rect clickRow = row;
                if (Prefs.DevMode)
                {
                    // width reserved equals rightPad
                    clickRow.width -= rightPad;
                }
                if (Widgets.ButtonInvisible(clickRow))
                {
                    Find.WindowStack.Add(new Dialog_InfoCard(def));
                }

                curY += rowHeight;
            }

            if (isTruncated)
            {
                Rect noticeRow = new Rect(0f, curY, viewRect.width, rowHeight);
                Widgets.DrawHighlightIfMouseover(noticeRow);
                var prevAnchor2 = Text.Anchor;
                Text.Anchor = TextAnchor.MiddleLeft;
                GUI.color = new Color(1f, 1f, 0.8f, 1f);
                Widgets.Label(noticeRow, "List limited to 500 items. Use filters or search.");
                GUI.color = Color.white;
                Text.Anchor = prevAnchor2;
                curY += rowHeight;
            }

            Widgets.EndScrollView();

            // Footer: counts smaller under the list
            int shown = cachedDefs?.Count ?? 0;
            int totalForMod = 0;
            try
            {
                var allForCounts = TryGetAllDefs(selectedDefType);
                if (selectedMod != null) allForCounts = allForCounts.Where(d => d?.modContentPack == selectedMod);
                // Also respect ThingClass filter if applicable
                if (selectedDefType == typeof(ThingDef) && selectedThingClass != null)
                {
                    allForCounts = allForCounts.Cast<ThingDef>().Where(td => td?.thingClass == selectedThingClass);
                }
                totalForMod = allForCounts.Count();
            }
            catch { }
            Rect footerRect = new Rect(inRect.x, listRect.yMax + 2f, inRect.width, footerHeight);
            var prevFont = Text.Font;
            Text.Font = GameFont.Tiny;
            Widgets.Label(footerRect, $"{shown} / {totalForMod}");
            Text.Font = prevFont;
        }

        private string BuildModDropdownLabel()
        {
            if (selectedMod == null)
            {
                int total = CountDefsForAllMods();
                return $"All mods ({total})";
            }
            int c = CountDefsForMod(selectedMod);
            return $"{selectedMod.Name} ({c})";
        }

        private int CountDefsForAllMods()
        {
            try
            {
                IEnumerable<Def> all = TryGetAllDefs(selectedDefType);
                if (selectedDefType == typeof(ThingDef) && selectedThingClass != null)
                {
                    all = all.Cast<ThingDef>().Where(td => td?.thingClass == selectedThingClass);
                }
                return all.Count();
            }
            catch { return 0; }
        }

        private int CountDefsForMod(ModContentPack mod)
        {
            try
            {
                IEnumerable<Def> all = TryGetAllDefs(selectedDefType).Where(d => d?.modContentPack == mod);
                if (selectedDefType == typeof(ThingDef) && selectedThingClass != null)
                {
                    all = all.Cast<ThingDef>().Where(td => td?.thingClass == selectedThingClass);
                }
                return all.Count();
            }
            catch { return 0; }
        }
    }

    public class Dialog_TextScroll : Window
    {
        private readonly string title;
        private readonly string baseDisplayContent;
        private string renderContent;
        private readonly string rawContent;
        private readonly string sourcePath;
        private Vector2 scroll = Vector2.zero;
        private string searchText = string.Empty;

        public override Vector2 InitialSize => new Vector2(900f, 600f);

        public Dialog_TextScroll(string title, string displayContent, string sourcePath = null, string rawContent = null)
        {
            this.title = title ?? "Text";
            this.baseDisplayContent = displayContent ?? string.Empty;
            this.renderContent = this.baseDisplayContent;
            this.rawContent = rawContent ?? displayContent ?? string.Empty;
            this.sourcePath = sourcePath ?? string.Empty;
            doCloseX = true;
            absorbInputAroundWindow = false;
            closeOnClickedOutside = false;
            draggable = true;
            resizeable = true;
            onlyOneOfTypeAllowed = false;
            optionalTitle = "<b>" + (this.title ?? string.Empty) + "</b>";
        }

        public override void OnAcceptKeyPressed()
        {
            // Prevent Enter from closing
        }

        public override void OnCancelKeyPressed()
        {
            // Prevent Esc from closing unintentionally
        }

        public override void DoWindowContents(Rect inRect)
        {
            Rect copyBtn = new Rect(inRect.x, inRect.y, 110f, 28f);
            if (Widgets.ButtonText(copyBtn, "Copy Raw XML"))
            {
                GUIUtility.systemCopyBuffer = rawContent;
                Messages.Message("Copied to clipboard", MessageTypeDefOf.TaskCompletion, false);
            }

            float y = copyBtn.yMax + 6f;

            if (!string.IsNullOrEmpty(sourcePath))
            {
                // Path row
                Rect pathLabel = new Rect(inRect.x, y, inRect.width - 100f, 22f);
                Widgets.Label(pathLabel, sourcePath);
                Rect copyPathBtn = new Rect(inRect.xMax - 90f, y, 90f, 22f);
                if (Widgets.ButtonText(copyPathBtn, "Copy Path"))
                {
                    GUIUtility.systemCopyBuffer = sourcePath;
                    Messages.Message("Path copied", MessageTypeDefOf.TaskCompletion, false);
                }
                y += 22f + 6f;
            }

            // Search row
            Rect searchLabel = new Rect(inRect.x, y, 60f, 24f);
            Widgets.Label(searchLabel, "Search:");
            Rect searchRect = new Rect(searchLabel.xMax + 6f, y, inRect.width - searchLabel.width - 6f, 24f);
            string prev = searchText;
            searchText = Widgets.TextField(searchRect, searchText);
            if (!string.Equals(prev, searchText))
            {
                renderContent = baseDisplayContent;
                // Auto-scroll to first match if any
                if (!string.IsNullOrWhiteSpace(searchText))
                {
                    float scrollTarget = 0f;
                    var lines = renderContent.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
                    // Use the available width below
                    float availableWidth = inRect.width - 16f;
                    bool found = false;
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i];
                        float h = Text.CalcHeight(line, availableWidth);
                        if (!found && line.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            scrollTarget = Math.Max(0f, scrollTarget - 4f);
                            scroll.y = scrollTarget;
                            found = true;
                        }
                        if (!found)
                        {
                            scrollTarget += h;
                        }
                        else
                        {
                            break;
                        }
                    }
                }
            }
            y += 24f + 6f;

            Rect viewOut = new Rect(inRect.x, y, inRect.width, inRect.height - (y - inRect.y));
            var prevAnchor = Text.Anchor;
            Text.Anchor = TextAnchor.UpperLeft;

            // Custom scroll with background highlight per line
            var linesAll = renderContent.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            float contentWidth = viewOut.width - 16f;
            // Compute total height
            float totalH = 0f;
            for (int i = 0; i < linesAll.Length; i++)
            {
                totalH += Text.CalcHeight(linesAll[i], contentWidth);
            }
            Rect inner = new Rect(0f, 0f, contentWidth, totalH);
            Widgets.BeginScrollView(viewOut, ref scroll, inner);

            float curY = 0f;
            Color oldGui = GUI.color;
            for (int i = 0; i < linesAll.Length; i++)
            {
                string line = linesAll[i];
                float lh = Text.CalcHeight(line, contentWidth);
                Rect lineRect = new Rect(0f, curY, contentWidth, lh);
                if (!string.IsNullOrWhiteSpace(searchText) && line.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    GUI.color = new Color(1f, 1f, 0f, 0.25f);
                    GUI.DrawTexture(lineRect, BaseContent.WhiteTex);
                    GUI.color = oldGui;
                }
                Widgets.Label(lineRect, line);
                curY += lh;
            }
            Widgets.EndScrollView();

            Text.Anchor = prevAnchor;
        }
    }

    internal static class DefXmlUtil
    {
        public static string TryGetXml(Def def, out string path)
        {
            path = string.Empty;
            if (def == null) return string.Empty;
            try
            {
                // Prefer reading original source XML if available to avoid crashes
                var src = TryReadDefSource(def, out var p);
                if (!string.IsNullOrEmpty(src))
                {
                    path = p ?? string.Empty;
                    return Truncate(src, 60000);
                }
            }
            catch (Exception ex)
            {
                Log.Error("[ThingsExplorer] Failed to get XML: " + ex);
                return "Error: " + ex.Message;
            }
            // Fallback minimal XML
            try
            {
                var root = new XElement(def.GetType().Name,
                    new XAttribute("defName", def.defName ?? string.Empty),
                    new XElement("label", def.label ?? string.Empty),
                    new XElement("mod", def.modContentPack?.Name ?? string.Empty)
                );
                return Truncate(root.ToString(SaveOptions.None), 60000);
            }
            catch (Exception)
            {
                return def.defName ?? def.LabelCap.Resolve() ?? def.ToString();
            }
        }

        private static string TryReadDefSource(Def def, out string foundPath)
        {
            try
            {
                var mcp = def.modContentPack;
                foundPath = string.Empty;
                if (mcp == null) return string.Empty;

                string root = mcp.RootDir;
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) { foundPath = string.Empty; return string.Empty; }

                // Try to get fileName from Def (public or non-public)
                string fileName = null;
                var fFile = typeof(Def).GetField("fileName", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                if (fFile != null)
                {
                    fileName = fFile.GetValue(def) as string;
                }

                var activeRoots = GetActiveContentFolders(mcp);
                if (activeRoots == null || activeRoots.Count == 0)
                {
                    activeRoots = new List<string>();
                    var latest = FindLatestVersionSubfolder(root);
                    if (!string.IsNullOrEmpty(latest)) activeRoots.Add(latest);
                    activeRoots.Add(root);
                }

                // Build candidates
                var candidates = new List<string>();
                if (!string.IsNullOrEmpty(fileName))
                {
                    foreach (var r in activeRoots)
                    {
                        candidates.Add(Path.Combine(r, "Defs", fileName));
                        candidates.Add(Path.Combine(r, fileName));
                    }
                }
                foreach (var r in activeRoots)
                {
                    foreach (var folder in new[] { "Defs", "Patches", string.Empty })
                    {
                        var dir = string.IsNullOrEmpty(folder) ? r : Path.Combine(r, folder);
                        if (!Directory.Exists(dir)) continue;
                        foreach (var p in Directory.EnumerateFiles(dir, "*.xml", SearchOption.AllDirectories))
                        {
                            candidates.Add(p);
                        }
                    }
                }

                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in candidates)
                {
                    if (!File.Exists(p)) continue;
                    if (!seen.Add(p)) continue;
                    try
                    {
                        if (!string.IsNullOrEmpty(def.defName) && !FileContainsString(p, def.defName))
                        {
                            continue;
                        }

                        using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        {
                            var xdoc = XDocument.Load(fs, LoadOptions.PreserveWhitespace);
                            var match = xdoc
                                .Descendants()
                                .FirstOrDefault(e =>
                                    (e.Name.LocalName.EndsWith("Def", StringComparison.OrdinalIgnoreCase) || (e.Parent != null && string.Equals(e.Parent.Name.LocalName, "Defs", StringComparison.OrdinalIgnoreCase)))
                                    && string.Equals(e.Element("defName")?.Value, def.defName, StringComparison.Ordinal)
                                );
                            if (match != null)
                            {
                                foundPath = p;
                                return match.ToString(SaveOptions.None);
                            }
                        }
                    }
                    catch { }
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[ThingsExplorer] Source XML read failed: " + ex.Message);
            }
            foundPath = string.Empty;
            return string.Empty;
        }

        private static List<string> GetActiveContentFolders(ModContentPack mcp)
        {
            try
            {
                var t = typeof(ModContentPack);
                var props = t.GetProperties(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
                    .Where(p => p.PropertyType != null && typeof(IEnumerable<string>).IsAssignableFrom(p.PropertyType) && p.Name.IndexOf("FoldersToLoad", StringComparison.OrdinalIgnoreCase) >= 0)
                    .ToList();
                foreach (var p in props)
                {
                    var val = p.GetValue(mcp) as IEnumerable<string>;
                    if (val != null)
                    {
                        return val.Where(d => !string.IsNullOrEmpty(d) && Directory.Exists(d)).ToList();
                    }
                }
                var meth = t.GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
                    .FirstOrDefault(m => m.GetParameters().Length == 0 && typeof(IEnumerable<string>).IsAssignableFrom(m.ReturnType) && m.Name.IndexOf("FoldersToLoad", StringComparison.OrdinalIgnoreCase) >= 0);
                if (meth != null)
                {
                    var val = meth.Invoke(mcp, null) as IEnumerable<string>;
                    if (val != null)
                    {
                        return val.Where(d => !string.IsNullOrEmpty(d) && Directory.Exists(d)).ToList();
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[ThingsExplorer] GetActiveContentFolders failed: " + ex.Message);
            }
            return new List<string>();
        }

        private static string FindLatestVersionSubfolder(string root)
        {
            try
            {
                var dirs = Directory.GetDirectories(root);
                Version best = null;
                string bestPath = null;
                foreach (var d in dirs)
                {
                    var name = Path.GetFileName(d);
                    if (string.IsNullOrEmpty(name)) continue;
                    // Quick filter: start with digit
                    if (name.Length == 0 || !char.IsDigit(name[0])) continue;
                    if (Version.TryParse(name, out var v))
                    {
                        if (best == null || v > best)
                        {
                            best = v;
                            bestPath = d;
                        }
                    }
                }
                return bestPath;
            }
            catch { }
            return null;
        }

        private static bool FileContainsString(string path, string token)
        {
            try
            {
                byte[] tokenBytes = System.Text.Encoding.UTF8.GetBytes(token);
                int chunkSize = 64 * 1024;
                int overlap = tokenBytes.Length;
                byte[] buffer = new byte[chunkSize + overlap];
                int bytesRead;
                int carry = 0;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    while ((bytesRead = fs.Read(buffer, carry, chunkSize)) > 0)
                    {
                        int total = carry + bytesRead;
                        for (int i = 0; i <= total - tokenBytes.Length; i++)
                        {
                            int k = 0;
                            while (k < tokenBytes.Length && buffer[i + k] == tokenBytes[k]) k++;
                            if (k == tokenBytes.Length) return true;
                        }
                        carry = Math.Min(overlap, total);
                        Array.Copy(buffer, total - carry, buffer, 0, carry);
                    }
                }
            }
            catch { }
            return false;
        }

        private static string Truncate(string s, int max)
        {
            if (string.IsNullOrEmpty(s) || s.Length <= max) return s ?? string.Empty;
            return s.Substring(0, max) + "\n... [truncated]";
        }
    }

    internal static class UiHelpers
    {
        public static void TryShowDefXml(Def def)
        {
            try
            {
                if (def != null && IsExternalXmlViewerLoaded())
                {
                    if (TryOpenExternalXmlViewer(def))
                    {
                        return;
                    }
                }
                string xml = DefXmlUtil.TryGetXml(def, out var path);
                if (string.IsNullOrEmpty(xml))
                {
                    Messages.Message("Empty XML output", MessageTypeDefOf.NeutralEvent, false);
                    return;
                }
                var title = def?.defName ?? def?.label ?? def?.LabelCap.Resolve() ?? "?";
                var highlighted = SyntaxHighlighter.PrepareXmlForDisplay(xml);
                Find.WindowStack.Add(new Dialog_TextScroll($"XML: {title}", highlighted, path, xml));
            }
            catch (Exception ex)
            {
                Log.Error("[ThingsExplorer] Failed to show XML: " + ex);
                Find.WindowStack.Add(new Dialog_InfoCard(def));
            }
        }

        public static void TryShowDefXmlInternal(Def def)
        {
            try
            {
                string xml = DefXmlUtil.TryGetXml(def, out var path);
                if (string.IsNullOrEmpty(xml))
                {
                    Messages.Message("Empty XML output", MessageTypeDefOf.NeutralEvent, false);
                    return;
                }
                var title = def?.defName ?? def?.label ?? def?.LabelCap.Resolve() ?? "?";
                var highlighted = SyntaxHighlighter.PrepareXmlForDisplay(xml);
                Find.WindowStack.Add(new Dialog_TextScroll($"XML: {title}", highlighted, path, xml));
            }
            catch (Exception ex)
            {
                Log.Error("[ThingsExplorer] Failed to show XML: " + ex);
            }
        }

        public static bool TryShowDefXmlExternal(Def def)
        {
            if (!IsExternalXmlViewerLoaded()) return false;
            return TryOpenExternalXmlViewer(def);
        }

        public static bool IsExternalXmlViewerLoaded()
        {
            try
            {
                Log.Warning("[ThingsExplorer] Checking for external XML viewer...");
                foreach (var m in LoadedModManager.RunningModsListForReading)
                {
                    if (m == null) continue;
                    // Try direct properties first
                    var pidProp = m.GetType().GetProperty("PackageId", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                    var pidNonUnique = m.GetType().GetProperty("PackageIdNonUnique", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                    string pid = pidProp?.GetValue(m) as string ?? pidNonUnique?.GetValue(m) as string;
                    if (!string.IsNullOrEmpty(pid)) Log.Warning($"[ThingsExplorer] Mod PID: {pid}");
                    if (!string.IsNullOrEmpty(pid) && pid.Equals("imranfish.xmldocumentviewer", StringComparison.OrdinalIgnoreCase))
                    {
                        Log.Warning("[ThingsExplorer] XML viewer detected by packageId");
                        return true;
                    }
                    // Fallback by name
                    if (!string.IsNullOrEmpty(m.Name) && m.Name.IndexOf("XML Document Viewer", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        Log.Warning("[ThingsExplorer] XML viewer detected by name");
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static bool TryOpenExternalXmlViewer(Def def)
        {
            try
            {
                Log.Warning("[ThingsExplorer] Trying to open external XML viewer...");
                var assemblies = AppDomain.CurrentDomain.GetAssemblies();
                Type viewerType = null;
                foreach (var asm in assemblies)
                {
                    try
                    {
                        viewerType = asm.GetTypes().FirstOrDefault(t => t != null && t.Name.Equals("Dialog_XmlDocumentViewer", StringComparison.Ordinal));
                        if (viewerType != null)
                        {
                            Log.Warning($"[ThingsExplorer] Found type in assembly: {asm.FullName}");
                            break;
                        }
                    }
                    catch { }
                }
                if (viewerType == null) return false;

                object BuildArg(Type t)
                {
                    if (typeof(Def).IsAssignableFrom(t)) return def;
                    if (t == typeof(string)) return "Final";
                    if (t == typeof(bool)) return false;
                    if (t == typeof(int)) return 0;
                    if (t == typeof(ModContentPack)) return def?.modContentPack;
                    if (!t.IsValueType) return null;
                    try { return Activator.CreateInstance(t); } catch { return null; }
                }

                var staticMethods = viewerType.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                    .Where(mi => mi.GetParameters().Any(p => typeof(Def).IsAssignableFrom(p.ParameterType)))
                    .ToList();
                foreach (var mi in staticMethods)
                {
                    try
                    {
                        var ps = mi.GetParameters();
                        var args = new object[ps.Length];
                        for (int i = 0; i < ps.Length; i++) args[i] = BuildArg(ps[i].ParameterType);
                        Log.Warning($"[ThingsExplorer] Invoking static {mi.DeclaringType?.FullName}.{mi.Name}({string.Join(", ", ps.Select(p => p.ParameterType.Name))})");
                        var result = mi.Invoke(null, args);
                        if (result is Window w)
                        {
                            Find.WindowStack.Add(w);
                            return true;
                        }
                        return true;
                    }
                    catch (Exception ex)
                    {
                        Log.Warning($"[ThingsExplorer] Static method failed: {mi.Name} - {ex.Message}");
                    }
                }

                var ctors = viewerType.GetConstructors(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                    .OrderByDescending(c => c.GetParameters().Length)
                    .ToList();
                foreach (var ci in ctors)
                {
                    Window inst = null;
                    try
                    {
                        var ps = ci.GetParameters();
                        var args = new object[ps.Length];
                        for (int i = 0; i < ps.Length; i++) args[i] = BuildArg(ps[i].ParameterType);
                        Log.Warning($"[ThingsExplorer] Invoking ctor {viewerType.FullName}({string.Join(", ", ps.Select(p => p.ParameterType.Name))})");
                        inst = ci.Invoke(args) as Window;
                    }
                    catch (Exception ex)
                    {
                        Log.Warning($"[ThingsExplorer] Ctor failed: {ex.Message}");
                    }
                    if (inst == null) continue;

                    try
                    {
                        var pfNames = new[] { "Def", "def", "TargetDef", "targetDef", "Target", "target", "DefToView", "defToView" };
                        foreach (var n in pfNames)
                        {
                            var prop = viewerType.GetProperty(n, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                            if (prop != null && prop.CanWrite && typeof(Def).IsAssignableFrom(prop.PropertyType))
                            {
                                prop.SetValue(inst, def);
                                Log.Warning($"[ThingsExplorer] Set property {n} on external viewer");
                                break;
                            }
                            var fld = viewerType.GetField(n, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                            if (fld != null && typeof(Def).IsAssignableFrom(fld.FieldType))
                            {
                                fld.SetValue(inst, def);
                                Log.Warning($"[ThingsExplorer] Set field {n} on external viewer");
                                break;
                            }
                        }

                        // Try to set XPath text and trigger search
                        string expr = $"//*[local-name()='defName' and text()='{def?.defName}']/parent::*";
                        var textTargets = viewerType.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
                            .Where(f => f.FieldType == typeof(string) && f.Name.IndexOf("xpath", StringComparison.OrdinalIgnoreCase) >= 0)
                            .ToList();
                        foreach (var f in textTargets)
                        {
                            try { f.SetValue(inst, expr); Log.Warning($"[ThingsExplorer] Set field {f.Name} for XPath expr"); } catch { }
                        }
                        var propTargets = viewerType.GetProperties(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
                            .Where(p => p.PropertyType == typeof(string) && p.CanWrite && p.Name.IndexOf("xpath", StringComparison.OrdinalIgnoreCase) >= 0)
                            .ToList();
                        foreach (var p in propTargets)
                        {
                            try { p.SetValue(inst, expr); Log.Warning($"[ThingsExplorer] Set property {p.Name} for XPath expr"); } catch { }
                        }
                        var searchMethod = viewerType.GetMethod("DoXPathSearch", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                        if (searchMethod != null)
                        {
                            try { Log.Warning("[ThingsExplorer] Calling DoXPathSearch()"); searchMethod.Invoke(inst, null); } catch (Exception ex) { Log.Warning("[ThingsExplorer] DoXPathSearch failed: " + ex.Message); }
                        }

                        Find.WindowStack.Add(inst);
                        return true;
                    }
                    catch (Exception ex)
                    {
                        Log.Warning("[ThingsExplorer] Failed to initialize external viewer instance: " + ex.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[ThingsExplorer] Failed to invoke external XML viewer: " + ex.Message);
            }
            return false;
        }
    }

    internal static class SyntaxHighlighter
    {
        public static string PrepareXmlForDisplay(string xml)
        {
            if (string.IsNullOrEmpty(xml)) return string.Empty;
            // Ensure line breaks; try pretty print
            string formatted = xml;
            try
            {
                formatted = XDocument.Parse(xml).ToString(SaveOptions.None);
            }
            catch { }

            var lines = formatted.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            System.Text.StringBuilder sb = new System.Text.StringBuilder(formatted.Length + 256);
            foreach (var raw in lines)
            {
                if (string.IsNullOrEmpty(raw)) { sb.Append("\n"); continue; }
                var trimmed = raw.TrimStart();
                if (trimmed.StartsWith("<!--"))
                {
                    // Comment line: grey, but keep safe '<' rendering
                    var safe = raw.Replace("<", "<\u200B");
                    sb.Append("<color=#808080>").Append(safe).Append("</color>\n");
                    continue;
                }

                sb.Append(ColorizeXmlLine(raw)).Append("\n");
            }
            return sb.ToString();
        }

        public static string ApplySearchHighlight(string content, string term)
        {
            if (string.IsNullOrWhiteSpace(content) || string.IsNullOrWhiteSpace(term)) return content;
            string needle = term;
            int nlen = needle.Length;
            var sb = new System.Text.StringBuilder(content.Length + 64);
            bool inRichTag = false;
            for (int i = 0; i < content.Length;)
            {
                char c = content[i];
                if (c == '<')
                {
                    // Detect rich text color tags only
                    if (i + 6 < content.Length && (content.Substring(i, 6).Equals("<color", StringComparison.OrdinalIgnoreCase) || (i + 8 < content.Length && content.Substring(i, 8).Equals("</color>", StringComparison.OrdinalIgnoreCase))))
                    {
                        inRichTag = true;
                    }
                    sb.Append(c);
                    i++;
                    continue;
                }
                if (inRichTag)
                {
                    sb.Append(c);
                    if (c == '>') inRichTag = false;
                    i++;
                    continue;
                }
                // Case-insensitive match outside rich tags
                if (i + nlen <= content.Length && content.Substring(i, nlen).Equals(needle, StringComparison.OrdinalIgnoreCase))
                {
                    sb.Append("<color=#FFF59D>");
                    sb.Append(content, i, nlen);
                    sb.Append("</color>");
                    i += nlen;
                }
                else
                {
                    sb.Append(c);
                    i++;
                }
            }
            return sb.ToString();
        }

        private static string ColorizeXmlLine(string line)
        {
            int len = line.Length;
            int i = 0;
            System.Text.StringBuilder outSb = new System.Text.StringBuilder(line.Length + 32);

            while (i < len)
            {
                char c = line[i];
                if (c == '<')
                {
                    int tagStart = i;
                    int closeIdx = line.IndexOf('>', i + 1);
                    if (closeIdx < 0)
                    {
                        // No closing '>', treat rest as text
                        outSb.Append(line.Substring(i).Replace("<", "<\u200B"));
                        break;
                    }

                    // Process tag content
                    int j = i + 1;
                    outSb.Append("<\u200B");
                    // closing or declaration
                    if (j < len && (line[j] == '/' || line[j] == '?'))
                    {
                        outSb.Append(line[j]);
                        j++;
                    }

                    // Tag name
                    int nameStart = j;
                    while (j < closeIdx && IsNameChar(line[j])) j++;
                    string tagName = line.Substring(nameStart, Math.Max(0, j - nameStart));
                    if (!string.IsNullOrEmpty(tagName))
                    {
                        outSb.Append("<color=#6CC6FF>").Append(tagName).Append("</color>");
                    }

                    // Attributes and rest until '>'
                    while (j < closeIdx)
                    {
                        char ch = line[j];
                        if (char.IsWhiteSpace(ch))
                        {
                            outSb.Append(ch);
                            j++;
                            continue;
                        }
                        if (ch == '/')
                        {
                            outSb.Append('/');
                            j++;
                            continue;
                        }
                        // Attribute name
                        int attrStart = j;
                        while (j < closeIdx && IsNameChar(line[j])) j++;
                        outSb.Append(line.Substring(attrStart, j - attrStart));
                        // Equals and value
                        while (j < closeIdx && char.IsWhiteSpace(line[j])) { outSb.Append(line[j]); j++; }
                        if (j < closeIdx && line[j] == '=') { outSb.Append('='); j++; }
                        while (j < closeIdx && char.IsWhiteSpace(line[j])) { outSb.Append(line[j]); j++; }
                        if (j < closeIdx && (line[j] == '\"' || line[j] == '\''))
                        {
                            char quote = line[j];
                            outSb.Append(quote);
                            j++;
                            int valStart = j;
                            while (j < closeIdx && line[j] != quote) j++;
                            string val = line.Substring(valStart, Math.Max(0, j - valStart));
                            outSb.Append("<color=#FFD36C>").Append(val).Append("</color>");
                            if (j < closeIdx) { outSb.Append(quote); j++; }
                        }
                    }

                    // Append closing '>'
                    outSb.Append('>');
                    i = closeIdx + 1;
                }
                else
                {
                    outSb.Append(c);
                    i++;
                }
            }

            return outSb.ToString();
        }

        private static bool IsNameChar(char c)
        {
            return char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == ':' || c == '.';
        }
    }
}



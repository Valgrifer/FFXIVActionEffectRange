using ActionEffectRange.Actions.Data;
using ActionEffectRange.Actions.Data.Template;
using ActionEffectRange.Actions.Enums;
using ActionEffectRange.Drawing;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.Controls.Builders;
using KamiToolKit.Core.Interfaces;
using KamiToolKit.Core.Primitives.NativeAddon;
using KamiToolKit.Core.Primitives.NodeBase;
using KamiToolKit.UI.Nodes;
using KamiToolKit.UI.Nodes.ComponentNode;
using KamiToolKit.UI.Nodes.Layout;
using System.Collections.Generic;
using System.Linq;

namespace ActionEffectRange.UI
{
    // Native (in-game addon) configuration window, built with KamiToolKit
    public class ConfigWindow : NativeAddon
    {
        private const float TabPadding = 10.0f;
        private const float ItemSpacing = 3.0f;
        private const float CategorySpacing = 14.0f;
        private const float ColourEditWidth = 260.0f;
        private static readonly float[] RowRatios = [0.55f, 0.45f];

        private ActionSearchAddon? searchAddon;
        private List<ActionEntry>? allActions;

        private ListNode<ActionEntry, ActionListItemNode>? blacklistNode;
        private ActionEntry? selectedBlacklisted;

        private ListNode<ActionEntry, ActionListItemNode>? coneListNode;
        private ActionEntry? selectedCone;
        private NumericInputNode? coneAngleInput;
        private NumericInputNode? coneOffsetInput;
        private int coneAngleDeg = 90;
        private int coneOffsetDeg = 0;

        // Advanced tab: rendering mode selector and the options of each mode
        private PaddedContentNode? advancedTab;
        private DropDownNode<PictomancyMode>? modeCombo;
        private VerticalListNode? dxOptions;         // overlay and projection
        private VerticalListNode? overlayOptions;
        private VerticalListNode? projectionOptions;
        private VerticalListNode? markerOptions;
        // Items of each group (the lists may also hold filler nodes)
        private readonly Dictionary<VerticalListNode, List<NodeBase>> groupItems = new();
        private List<NodeBase>? currentGroupItems;
        private readonly List<List<NodeBase>> builtGroupItems = new();   // in build order
        // Controls that only apply with Pictomancy (greyed out without it)
        private readonly List<Action<bool>> pictomancyControls = new();

        private ListNode<ActionEntry, ActionListItemNode>? styleListNode;
        private ActionEntry? selectedStyled;
        private ActionStyleEditorWindow? styleEditor;

        protected override unsafe void OnSetup(AtkUnitBase* addon, Span<AtkValue> atkValueSpan)
        {
            base.OnSetup(addon, atkValueSpan);
            pictomancyControls.Clear();
            groupItems.Clear();
            builtGroupItems.Clear();

            var root = NativeUiBuilder.Create(ContentSize, ContentStartPosition, b => b
                .TabbedContent(tabs => tabs
                    .AddTab("General", Padded(BuildGeneralTab))
                    .AddTab("Style", Padded(BuildStyleTab))
                    .AddTab("Action styles", Padded(BuildActionStyleTab))
                    .AddTab("Blacklist", Padded(BuildBlacklistTab))
                    .AddTab("Cone AoEs", Padded(BuildConeTab))
                    .AddTab("Advanced", advancedTab = Padded(BuildAdvancedTab))));
            ((NodeBase)root).AttachNode(this);
            AssignGroupItems(dxOptions, overlayOptions, projectionOptions, markerOptions);
            UpdateRenderingOptions();
        }

        protected override unsafe void OnShow(AtkUnitBase* addon)
        {
            base.OnShow(addon);
            // Lists build their rows before they have their final size
            RebuildLists();
            UpdateRenderingOptions();
        }

        // Shows the options of the selected rendering mode only; the selector and
        //  the options are greyed out while Pictomancy is not used
        private void UpdateRenderingOptions()
        {
            var mode = Config.PictomancyMode;
            ShowGroup(dxOptions, mode != PictomancyMode.GameMarkers);
            ShowGroup(overlayOptions, mode == PictomancyMode.Overlay);
            ShowGroup(projectionOptions, mode == PictomancyMode.Projection);
            ShowGroup(markerOptions, mode == PictomancyMode.GameMarkers);
            modeCombo?.IsEnabled = Config.UsePictomancy;
            foreach (var setEnabled in pictomancyControls)
                setEnabled(Config.UsePictomancy);
            advancedTab?.UpdateLayout();
            UpdateCollisionNodes();
        }

        // Hidden groups take no room
        private void ShowGroup(VerticalListNode? group, bool visible)
        {
            if (group == null) return;
            group.IsVisible = visible;
            var height = 0f;
            if (visible && groupItems.TryGetValue(group, out var items))
            {
                foreach (var node in items) height += node.Height;
                if (items.Count > 1) height += group.ItemSpacing * (items.Count - 1);
            }
            group.Height = height;
        }

        // Starts / ends the items of a group built with VerticalList
        private void BeginGroup()
        {
            currentGroupItems = new();
            builtGroupItems.Add(currentGroupItems);
        }

        // Called once the tab is built, with the groups in build order
        private void AssignGroupItems(params VerticalListNode?[] groups)
        {
            for (var i = 0; i < groups.Length && i < builtGroupItems.Count; i++)
                if (groups[i] != null) groupItems[groups[i]!] = builtGroupItems[i];
            builtGroupItems.Clear();
            currentGroupItems = null;
        }

        private void GroupItem(object node)
        {
            if (node is NodeBase n) currentGroupItems?.Add(n);
        }

        // Greyed out with the other Pictomancy controls
        private void PictomancyControl(object node)
        {
            if (node is CheckboxNode checkbox)
                pictomancyControls.Add(v => checkbox.IsEnabled = v);
            else if (node is SliderInputNode slider)
                pictomancyControls.Add(v => slider.IsEnabled = v);
        }

        private static readonly List<PictomancyMode> PictomancyModes =
            [PictomancyMode.Overlay, PictomancyMode.Projection, PictomancyMode.GameMarkers];

        private static string PictomancyModeName(PictomancyMode mode) => mode switch
        {
            PictomancyMode.Projection => "Projected onto the terrain",
            PictomancyMode.GameMarkers => "Game AoE markers",
            _ => "Overlay",
        };

        protected override unsafe void OnUpdate(AtkUnitBase* addon)
        {
            base.OnUpdate(addon);
            SliderInputNode.SyncAll();
        }

        private unsafe void UpdateCollisionNodes()
        {
            AtkUnitBase* addon = this;
            if (addon != null) addon->UpdateCollisionNodeList(false);
        }

        private void RebuildLists()
        {
            blacklistNode?.FullRebuild();
            coneListNode?.FullRebuild();
            styleListNode?.FullRebuild();
            ListHelpers.EnsureMinScrollThumb(blacklistNode);
            ListHelpers.EnsureMinScrollThumb(coneListNode);
            ListHelpers.EnsureMinScrollThumb(styleListNode);
            selectedBlacklisted = null;
            selectedCone = null;
            selectedStyled = null;
        }

        protected override unsafe void OnFinalize(AtkUnitBase* addon)
        {
            blacklistNode = null;
            coneListNode = null;
            advancedTab = null;
            modeCombo = null;
            dxOptions = overlayOptions = projectionOptions = markerOptions = null;
            pictomancyControls.Clear();
            coneAngleInput = null;
            coneOffsetInput = null;
            selectedBlacklisted = null;
            selectedCone = null;
            styleListNode = null;
            selectedStyled = null;
            ActionData.SaveCustomisedData(writeToFile: true);
            base.OnFinalize(addon);
        }

        public override void Dispose()
        {
            searchAddon?.Dispose();
            searchAddon = null;
            styleEditor?.Dispose();
            styleEditor = null;
            base.Dispose();
            GC.SuppressFinalize(this);
        }

        public override async System.Threading.Tasks.ValueTask DisposeAsync()
        {
            if (searchAddon != null) await searchAddon.DisposeAsync();
            searchAddon = null;
            if (styleEditor != null) await styleEditor.DisposeAsync();
            styleEditor = null;
            await base.DisposeAsync();
            GC.SuppressFinalize(this);
        }

        #region Tabs

        private void BuildGeneralTab(NodeBuilder b) => b
            .Checkbox("Enable plugin", Config.Enabled, v => Set(() => Config.Enabled = v))
            .Checkbox("Enable in PvP zones", Config.EnabledPvP, v => Set(() => Config.EnabledPvP = v))
            .Spacer(CategorySpacing)
            .CategoryLabel("Actions to draw")
            .Checkbox("Beneficial actions", Config.DrawBeneficial,
                v => Set(() => Config.DrawBeneficial = v),
                n => Tooltip(n, "Draw the effect range of actions with beneficial effects,\nsuch as heals and buffs."))
            .Checkbox("Harmful actions", Config.DrawHarmful,
                v => Set(() => Config.DrawHarmful = v),
                n => Tooltip(n, "Draw the effect range of actions with harmful effects,\nsuch as attacks and debuffs."))
            .Checkbox("Ground-targeted actions", Config.DrawGT,
                v => Set(() => Config.DrawGT = v))
            .Checkbox("Special/Artillery actions", Config.DrawEx,
                v => Set(() => Config.DrawEx = v),
                n => Tooltip(n, "Also draw actions of category " +
                    $"\"{ActionData.GetActionCategoryName(ActionCategory.Special)}\" or " +
                    $"\"{ActionData.GetActionCategoryName(ActionCategory.Artillery)}\"\n" +
                    "(duty actions, mounts, transformations...).\n" +
                    "Drawing for these actions may be very inaccurate."))
            .Spacer(CategorySpacing)
            .CategoryLabel("Pets")
            .TextWrapped("Also draw the AoE actions of your pet or summoned companion,\n" +
                "depending on your current job.", 2)
            .HorizontalList(h => h
                .Checkbox(JobAbbr(32, "DRK"), Config.DrawPetsDrk,
                    v => Set(() => Config.DrawPetsDrk = v), n => ((NodeBase)n).Width = 68)
                .Checkbox(JobAbbr(28, "SCH"), Config.DrawPetsSch,
                    v => Set(() => Config.DrawPetsSch = v), n => ((NodeBase)n).Width = 68)
                .Checkbox(JobAbbr(31, "MCH"), Config.DrawPetsMch,
                    v => Set(() => Config.DrawPetsMch = v), n => ((NodeBase)n).Width = 68)
                .Checkbox($"{JobAbbr(26, "ACN")}/{JobAbbr(27, "SMN")}", Config.DrawPetsAcnSmn,
                    v => Set(() => Config.DrawPetsAcnSmn = v), n => ((NodeBase)n).Width = 100)
                .Checkbox(JobAbbr(43, "BST"), Config.DrawPetsBst,
                    v => Set(() => Config.DrawPetsBst = v), n => ((NodeBase)n).Width = 68)
                .Checkbox("Other", Config.DrawPetsOther,
                    v => Set(() => Config.DrawPetsOther = v), n => ((NodeBase)n).Width = 80),
                n => { n.Height = 24; ((LayoutListNode)n).ItemSpacing = 6; })
            .Spacer(CategorySpacing)
            .CategoryLabel("Large effect ranges")
            .Row("Circle/donut AoEs", r => r.Combo(
                    Enumerable.Range(0, Configuration.LargeDrawOptions.Length).ToList(),
                    Config.LargeDrawOpt,
                    v => Set(() => Config.LargeDrawOpt = v),
                    v => Configuration.LargeDrawOptions[v]),
                RowRatios)
            .Row("Apply to effect range >=", r => r.InputInt(
                    Config.LargeThreshold, 5, 55,
                    v => Set(() => Config.LargeThreshold = v),
                    n => Tooltip(n, "E.g. with 15, Medica and Medica II are affected, but not Cure III.")),
                RowRatios);

        private void BuildAdvancedTab(NodeBuilder b) => b
            .CategoryLabel("Debug")
            .Checkbox("Log debug info to the Dalamud log", Config.LogDebug,
                v => Set(() => Config.LogDebug = v))
            .Spacer(CategorySpacing)
            .CategoryLabel("Rendering")
            .Checkbox("Use Pictomancy library", Config.UsePictomancy,
                v => { Set(() => Config.UsePictomancy = v); UpdateRenderingOptions(); },
                n => Tooltip(n, "Draw with the Pictomancy library instead of ImGui:\n" +
                    "shapes are drawn in the 3D world.\n" +
                    "If it fails to start, the default renderer is used (see the log)."))
            .Row("Rendering mode", r => r.Combo(PictomancyModes, Config.PictomancyMode,
                    v => { Set(() => Config.PictomancyMode = v); UpdateRenderingOptions(); },
                    v => PictomancyModeName(v), out modeCombo),
                RowRatios)
            .VerticalList(g => { BeginGroup(); g
                .Checkbox("Hide drawings under the game UI", Config.PictomancyHideUnderUi,
                    v => Set(() => Config.PictomancyHideUnderUi = v),
                    n => { GroupItem(n); PictomancyControl(n); Tooltip(n, "Drawings do not cover the native UI.\n" +
                        "May not work with 3D resolution scaling below 100%."); })
                .Row("Max opacity", r => r.SliderInput(
                        Config.PictomancyMaxAlpha, 0, 255, 1, 0,
                        v => Set(() => Config.PictomancyMaxAlpha = (int)v),
                        n => { PictomancyControl(n); Tooltip(n.Slider, "Maximum opacity of all drawings (0-255)."); }),
                    RowRatios, GroupItem); },
                out dxOptions, n => n.ItemSpacing = ItemSpacing)
            .VerticalList(g => { BeginGroup(); g
                .Checkbox("Draw under characters and scenery", Config.PictomancyOcclusion,
                    v => Set(() => Config.PictomancyOcclusion = v),
                    n => { GroupItem(n); PictomancyControl(n); Tooltip(n, "Parts of the drawings behind characters,\n" +
                        "walls or other scenery are hidden (or faded)."); })
                .Row("Opacity when hidden", r => r.SliderInput(
                        Config.PictomancyOccludedAlpha, 0, 1, .05f, 2,
                        v => Set(() => Config.PictomancyOccludedAlpha = v),
                        n => { PictomancyControl(n); Tooltip(n.Slider, "0: hidden parts are invisible; 1: fully visible."); }),
                    RowRatios, GroupItem)
                .Row("Ground tolerance (m)", r => r.SliderInput(
                        Config.PictomancyOcclusionTolerance, 0, 3, .1f, 1,
                        v => Set(() => Config.PictomancyOcclusionTolerance = v),
                        n => { PictomancyControl(n); Tooltip(n.Slider, "Drawings are flat: parts at most this far below\n" +
                            "uneven ground are still drawn."); }),
                    RowRatios, GroupItem); },
                out overlayOptions, n => n.ItemSpacing = ItemSpacing)
            .VerticalList(g => { BeginGroup(); g
                .Row("Projection height (m)", r => r.SliderInput(
                        Config.PictomancyProjectionHeight, .5f, 10, .5f, 1,
                        v => Set(() => Config.PictomancyProjectionHeight = v),
                        n => { PictomancyControl(n); Tooltip(n.Slider, "Fills and outlines follow the ground and scenery and\n" +
                            "are not drawn over characters or behind walls.\n" +
                            "Terrain this far above or below the shape is covered."); }),
                    RowRatios, GroupItem); },
                out projectionOptions, n => n.ItemSpacing = ItemSpacing)
            .VerticalList(g => { BeginGroup(); g
                .Checkbox("Plain markers (no appearing animation, greys)", Config.GameVfxPlain,
                    v => Set(() => Config.GameVfxPlain = v),
                    n => { GroupItem(n); PictomancyControl(n); Tooltip(n, "The game draws its own AoE markers in the 3D scene\n" +
                        "(also shown correctly in VR). Only some cone angles and\n" +
                        "donut sizes exist: the others are drawn as an overlay.\n" +
                        "Markers take the outline colour; fill and outline options do not apply.\n\n" +
                        "Plain: copies made from your game files, shown at once in\n" +
                        "their final state and in greys. Off: the game's orange markers."); })
                .Row("Marker intensity", r => r.SliderInput(
                        Config.GameVfxIntensity, .1f, 3, .1f, 1,
                        v => Set(() => Config.GameVfxIntensity = v),
                        n => { PictomancyControl(n); Tooltip(n.Slider, "Opacity of the game markers; above 1 they get brighter."); }),
                    RowRatios, GroupItem); },
                out markerOptions, n => n.ItemSpacing = ItemSpacing);

        private void BuildStyleTab(NodeBuilder b) => b
            .CategoryLabel("Colours")
            .HorizontalList(h => h
                .ColorEdit4("Beneficial actions", Config.BeneficialColour, new Vector4(.5f, .5f, 1, 1),
                    v => Set(() => Config.BeneficialColour = v),
                    configure: n => ((NodeBase)n).Width = ColourEditWidth)
                .TextButton("Test", () => EffectRangeDrawing.DrawColourTest(beneficial: true),
                    n => n.Width = 80),
                n => { n.Height = 26; ((LayoutListNode)n).ItemSpacing = 6; })
            .HorizontalList(h => h
                .ColorEdit4("Harmful actions", Config.HarmfulColour, new Vector4(1, .5f, .5f, 1),
                    v => Set(() => Config.HarmfulColour = v),
                    configure: n => ((NodeBase)n).Width = ColourEditWidth)
                .TextButton("Test", () => EffectRangeDrawing.DrawColourTest(beneficial: false),
                    n => n.Width = 80),
                n => { n.Height = 26; ((LayoutListNode)n).ItemSpacing = 6; })
            .Spacer(CategorySpacing)
            .CategoryLabel("Shape")
            .Checkbox("Draw outline (outer ring)", Config.OuterRing,
                v => Set(() => Config.OuterRing = v))
            .Row("Outline thickness", r => r.SliderInput(
                    Config.Thickness, 1, 50, 1, 0, v => Set(() => Config.Thickness = (int)v)),
                RowRatios)
            .Checkbox("Fill", Config.Filled, v => Set(() => Config.Filled = v))
            .Row("Fill opacity", r => r.SliderInput(
                    Config.FillAlpha, 0, ActionStyleEditorWindow.MaxFillAlpha, .01f, 2,
                    v => Set(() => Config.FillAlpha = v)),
                RowRatios)
            .Row("Smoothness (segments)", r => r.SliderInput(
                    Config.NumSegments, 40, 500, 1, 0, v => Set(() => Config.NumSegments = (int)v),
                    n => Tooltip(n.Slider, "The larger the number, the smoother the shapes.")),
                RowRatios)
            .Spacer(CategorySpacing)
            .CategoryLabel("Timing")
            .Row("Delay before drawing (s)", r => r.SliderInput(
                    Config.DrawDelay, 0, 2, .05f, 2, v => Set(() => Config.DrawDelay = v)),
                RowRatios)
            .Row("Keep drawn for (s)", r => r.SliderInput(
                    Config.PersistSeconds, .1f, 30, .1f, 1, v => Set(() => Config.PersistSeconds = v)),
                RowRatios)
            .Spacer(CategorySpacing)
            .CategoryLabel("Casting")
            .Checkbox("Draw while casting", Config.DrawWhenCasting,
                v => Set(() => Config.DrawWhenCasting = v),
                n => Tooltip(n, "Also draw the effect range while you are casting an AoE action.\n" +
                    "Only in PvE areas."))
            .ColorEdit4("Casting colour", Config.DrawWhenCastingColour, new Vector4(1, 1, .5f, 1),
                v => Set(() => Config.DrawWhenCastingColour = v))
            .Checkbox("Keep drawn until the cast ends", Config.DrawWhenCastingUntilCastEnd,
                v => Set(() => Config.DrawWhenCastingUntilCastEnd = v),
                n => Tooltip(n, "Otherwise the drawing is removed after the duration set in Timing."));

        // Lists fill the remaining height below them, so they are always added last
        private void BuildBlacklistTab(NodeBuilder b) => b
            .TextWrapped("Actions in this list are never drawn.", 1)
            .Spacer(4)
            .HorizontalList(h => h
                .TextButton("Add actions...", () => OpenActionSearch("Blacklist actions", AddToBlacklist,
                        row => row.EffectRange > 0),
                    n => n.Width = 140)
                .TextButton("Remove selected", RemoveFromBlacklist, n => n.Width = 140),
                n => { n.Height = 26; ((LayoutListNode)n).ItemSpacing = 6; })
            .Spacer(4)
            .List<ActionEntry, ActionListItemNode>(BlacklistEntries(),
                e => selectedBlacklisted = e, out blacklistNode,
                n => n.PlaceholderString = "No blacklisted action.");

        private void BuildConeTab(NodeBuilder b) => b
            .TextWrapped("Override the central angle and rotation of cone AoEs\n" +
                "whose default drawing is wrong.", 2)
            .Spacer(4)
            .Row("Central angle (degrees)", r => r.InputInt(
                    coneAngleDeg, 1, 360, v => coneAngleDeg = v, out coneAngleInput),
                RowRatios)
            .Row("Rotation offset (degrees)", r => r.InputInt(
                    coneOffsetDeg, 0, 359, v => coneOffsetDeg = v, out coneOffsetInput,
                    n => Tooltip(n, "Rotation of the cone relative to the direction it is facing.")),
                RowRatios)
            .Spacer(4)
            .HorizontalList(h => h
                .TextButton("Add actions...", () => OpenActionSearch("Cone AoE actions", AddCones,
                        row => row.CastType is (byte)ActionAoEType.Cone or (byte)ActionAoEType.Cone2),
                    n => n.Width = 120)
                .TextButton("Apply to selected", ApplyToSelectedCone, n => n.Width = 140)
                .TextButton("Remove selected", RemoveCone, n => n.Width = 140),
                n => { n.Height = 26; ((LayoutListNode)n).ItemSpacing = 6; })
            .Spacer(4)
            .List<ActionEntry, ActionListItemNode>(ConeEntries(),
                OnConeSelected, out coneListNode,
                n => n.PlaceholderString = "No customised cone AoE.");

        private void BuildActionStyleTab(NodeBuilder b) => b
            .TextWrapped("Custom drawing style per class/job AoE action, replacing the\n" +
                "global colours and style. Click an action to edit its style.", 2)
            .Spacer(4)
            .HorizontalList(h => h
                .TextButton("Add actions...", () => OpenActionSearch("Class/job AoE actions",
                        AddStyledActions, IsClassJobAoEAction),
                    n => n.Width = 130)
                .TextButton("Edit selected", () => OpenStyleEditor(selectedStyled),
                    n => n.Width = 130)
                .TextButton("Remove selected", RemoveStyledAction, n => n.Width = 140),
                n => { n.Height = 26; ((LayoutListNode)n).ItemSpacing = 6; })
            .Spacer(4)
            .List<ActionEntry, ActionListItemNode>(StyleEntries(),
                OnStyledActionClicked, out styleListNode,
                n => n.PlaceholderString = "No action with a custom style.");

        #endregion

        #region Action styles data

        // AoE actions tied to a class/job, including role actions
        // (e.g. Reprisal: no single class/job, but a class/job category)
        private static bool IsClassJobAoEAction(Lumina.Excel.Sheets.Action row)
            => row.EffectRange > 0 && (row.ClassJobCategory.RowId > 1 || row.IsPvP);

        private static List<ActionEntry> StyleEntries()
            => ActionData.GetCustomisedActionStyleListCopy()
                .Select(i => ActionEntry.FromId(i.ActionId))
                .OrderBy(e => e.Description, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(e => e.ActionId).ToList();

        private void OnStyledActionClicked(ActionEntry? entry)
        {
            selectedStyled = entry;
            OpenStyleEditor(entry);
        }

        // One editor window at a time, for the clicked action
        private void OpenStyleEditor(ActionEntry? entry)
        {
            if (entry == null) return;
            CloseStyleEditor();
            styleEditor = new ActionStyleEditorWindow
            {
                ActionId = entry.ActionId,
                InternalName = "AERActionStyleEditor",
                Title = "Action style",
                Subtitle = entry.Description,
                Size = new Vector2(420, 300),
            };
            styleEditor.Open();
        }

        private void CloseStyleEditor()
        {
            styleEditor?.Dispose();
            styleEditor = null;
        }

        // Added actions start from the global style, then are edited one by one
        private void AddStyledActions(List<ActionEntry> entries)
        {
            foreach (var e in entries)
                if (!ActionData.TryGetActionStyle(e.ActionId, out _))
                    ActionData.SetActionStyle(ActionStyleEditorWindow.DefaultStyle(e.ActionId));
            SaveCustomised();
            RefreshLists();
        }

        private void RemoveStyledAction()
        {
            if (selectedStyled == null) return;
            if (styleEditor?.ActionId == selectedStyled.ActionId) CloseStyleEditor();
            ActionData.RemoveFromActionStyleList(selectedStyled.ActionId);
            SaveCustomised();
            RefreshLists();
        }

        #endregion

        #region Blacklist / cone data

        private static List<ActionEntry> BlacklistEntries()
            => ActionData.GetCustomisedActionBlacklistCopy()
                .Select(i => ActionEntry.FromId(i.ActionId))
                .OrderBy(e => e.ActionId).ToList();

        private static List<ActionEntry> ConeEntries()
            => ActionData.GetCustomisedConeAoEAngleListCopy()
                .Select(i => ActionEntry.FromId(i.ActionId,
                    $"Angle {ActionDataInterfacing.CycleToDeg(i.CentralAngleCycles):0}°, " +
                    $"offset {ActionDataInterfacing.RadToDeg(i.RotationOffset):0}°"))
                .OrderBy(e => e.ActionId).ToList();

        private void AddToBlacklist(List<ActionEntry> entries)
        {
            foreach (var e in entries) ActionData.AddToActionBlacklist(e.ActionId);
            SaveCustomised();
            RefreshLists();
        }

        private void RemoveFromBlacklist()
        {
            if (selectedBlacklisted == null) return;
            ActionData.RemoveFromActionBlacklist(selectedBlacklisted.ActionId);
            selectedBlacklisted = null;
            SaveCustomised();
            RefreshLists();
        }

        private void OnConeSelected(ActionEntry? entry)
        {
            selectedCone = entry;
            if (entry == null) return;
            var item = ActionData.GetCustomisedConeAoEAngleListCopy()
                .FirstOrDefault(i => i.ActionId == entry.ActionId);
            if (item == null) return;
            coneAngleDeg = (int)MathF.Round(ActionDataInterfacing.CycleToDeg(item.CentralAngleCycles));
            coneOffsetDeg = (int)MathF.Round(ActionDataInterfacing.RadToDeg(item.RotationOffset));
            coneAngleInput?.Value = coneAngleDeg;
            coneOffsetInput?.Value = coneOffsetDeg;
        }

        private void AddCones(List<ActionEntry> entries)
        {
            foreach (var e in entries) SetCone(e.ActionId);
            SaveCustomised();
            RefreshLists();
        }

        private void ApplyToSelectedCone()
        {
            if (selectedCone == null) return;
            SetCone(selectedCone.ActionId);
            SaveCustomised();
            RefreshLists();
        }

        private void SetCone(uint actionId)
        {
            ActionData.RemoveFromConeAoEAngleList(actionId);
            ActionData.AddToConeAoEAngleList(actionId,
                ActionDataInterfacing.DegToCycle(coneAngleDeg),
                ActionDataInterfacing.DegToRad(coneOffsetDeg));
        }

        private void RemoveCone()
        {
            if (selectedCone == null) return;
            ActionData.RemoveFromConeAoEAngleList(selectedCone.ActionId);
            selectedCone = null;
            SaveCustomised();
            RefreshLists();
        }

        private void RefreshLists()
        {
            blacklistNode?.Options = BlacklistEntries();
            coneListNode?.Options = ConeEntries();
            styleListNode?.Options = StyleEntries();
            RebuildLists();
            // The game only hit-tests nodes in the addon's collision list, which the
            // list updates on scroll but not when its content changes
            UpdateCollisionNodes();
        }

        private static void SaveCustomised()
            => ActionData.SaveCustomisedData(writeToFile: true);

        #endregion

        #region Helpers

        private void OpenActionSearch(string title,
            Action<List<ActionEntry>> onConfirmed, Func<Lumina.Excel.Sheets.Action, bool>? filter = null)
        {
            allActions ??= ActionData.ActionExcelSheet
                .Where(row => row.RowId > 0 && ActionData.IsPlayerCombatAction(row))
                .Select(row => ActionEntry.FromRow(row))
                .ToList();

            searchAddon?.Dispose();
            searchAddon = new ActionSearchAddon
            {
                InternalName = "AERActionSearch",
                Title = title,
                Size = new Vector2(420, 520),
                AllowMultiselect = true,
                OptionsList = filter == null ? allActions
                    : allActions.Where(e => ActionData.GetActionExcelRow(e.ActionId) is { } row
                        && filter(row)).ToList(),
                ConfirmedSelections = onConfirmed,
            };
            searchAddon.Open();
        }

        // Class/job abbreviation in the client language
        private static string JobAbbr(uint classJobId, string fallback)
        {
            var abbr = DataManager.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>()
                .GetRowOrDefault(classJobId)?.Abbreviation.ExtractText();
            return string.IsNullOrEmpty(abbr) ? fallback : abbr;
        }

        private static PaddedContentNode Padded(Action<NodeBuilder> build)
            => new(build, TabPadding, ItemSpacing);

        private static void Set(Action apply)
        {
            apply();
            Config.Save();
            RefreshConfig();
        }

        private static void Tooltip(object node, string text)
        {
            if (node is ITextTooltip t) t.TextTooltip = text;
        }

        #endregion
    }
}

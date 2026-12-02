// Copyright (C) 2026 XuFly
// SPDX-License-Identifier: GPL-3.0-only
// See LICENSE and NOTICE for license terms and warranty disclaimer.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace ProbablyStolenMixer
{
    public sealed class MixerMachine
    {
        private const string LegacyPercentTag = "XUFLY_MIX_PERCENT_TENTHS";
        private const string PercentTag = "XUFLY_MIX_PERCENT_THOUSANDTHS";
        private const string LiquidTag = "XUFLY_MIX_LIQUID";
        private const string AutomaticModeTag = "XUFLY_MIX_AUTOMATIC";
        private const string DoseTag = "XUFLY_MIX_DOSE_UL";
        private const string AmountModeTag = "XUFLY_MIX_COMPONENT_AMOUNT_MODE";
        private const string AmountGoalTag = "XUFLY_MIX_COMPONENT_GOAL_UL";
        private MachineryStack percentControls;
        private MachineryStack volumeControls;
        private MachineryStack controls;
        private enum Mode { FixedDose, Ratio, TopUp }
        private MixerDropdown modeDropdown;
        private readonly MachineryText modeLockHint = new MachineryText();
        private CustomUIWindow detectorDialog;
        private bool detectorAvailable;
        private readonly GameSlotInventory target = new GameSlotInventory(2, 3);
        private readonly GameSlotInventory source = new GameSlotInventory(2, 3);
        private readonly GameGridInventory modules = new GameGridInventory(4, 4);
        private readonly MachineryText metering = new MachineryText();
        private readonly MachineryText moduleHint = new MachineryText();
        private MixerDropdown componentDropdown;
        private readonly List<Liquid> componentChoices = new List<Liquid>();
        private readonly MachineryText targetInfo = new MachineryText();
        private readonly MachineryText sourceInfo = new MachineryText();
        private readonly MachineryText preview = new MachineryText();
        private readonly MachineryText status = new MachineryText();
        private readonly MachinerySlider slider = new MachinerySlider(30f, MixerDropdown.ControlWidth).SetRange(0f, 100f, 0.1f);
        private GameItem machine;
        private readonly List<Action> refreshLabels = new List<Action>();
        private string statusKey;
        private object[] statusArgs = Array.Empty<object>();

        private MachineryButton Button(string key, Action action) => Button(() => L10n.Text(key), action);

        private MachineryButton Button(Func<string> label, Action action, string tip = null)
        {
            // Some captions depend on tags; read them after the machine has been built.
            string previous = null;
            var button = new MachineryButton("", action);
            refreshLabels.Add(() =>
            {
                string current = label();
                if (current != previous) { button.SetText(current); previous = current; }
                if (tip != null) button.SetDescription(L10n.Text(tip));
            });
            return button;
        }

        private MachineryPanel Panel(string key, PixelElement content, string role)
        {
            var panel = MachineHelper.Panel(L10n.Text(key), content, role);
            string previous = L10n.Text(key);
            refreshLabels.Add(() =>
            {
                string current = L10n.Text(key);
                if (current != previous) { panel.SetLabel(current); previous = current; }
            });
            return panel;
        }

        private void Status(string key, params object[] args)
        {
            statusKey = key;
            statusArgs = args;
            status.handler.gameObject.SetActive(key != null);
            Text(status, key == null ? "" : L10n.Text(key, args));
            controls.Validate();
        }

        public static GameItem Create() => new MixerMachine().Build();

        private GameItem Build()
        {
            target.mayInventoryAddItemFunc = (item, _) => AcceptBottle(item);
            source.mayInventoryAddItemFunc = (item, _) => AcceptBottle(item);
            modeDropdown = new MixerDropdown("Mixer mode dropdown", SelectMode);
            componentDropdown = new MixerDropdown("Mixer component dropdown", SelectLiquid);
            percentControls = MachineryStack.Vertical(slider, MachineryStack.Horizontal(
                Button(() => L10n.Text("decrease_percent", StepText), () => ChangePercent(-1), "tip_step_percent"),
                Button(() => L10n.Text("percent_label", TargetPercent.Format(Percent)), OpenPercentInput, "tip_percent"),
                Button(() => L10n.Text("increase_percent", StepText), () => ChangePercent(1), "tip_step_percent")));
            volumeControls = MachineryStack.Horizontal(
                Button(() => L10n.Text("decrease_dose", DoseStepText), () => ChangeDose(-1), "tip_step_dose"),
                Button(() => L10n.Text(AmountMode ? "amount_label" : "dose_label", Number(VolumeSetting / 1000.0)), OpenDoseInput, "tip_dose"),
                Button(() => L10n.Text("increase_dose", DoseStepText), () => ChangeDose(1), "tip_step_dose"));
            componentDropdown.handler.gameObject.SetActive(false);
            percentControls.handler.gameObject.SetActive(false);
            status.handler.gameObject.SetActive(false);
            controls = MachineryStack.Vertical(modeDropdown, modeLockHint,
                componentDropdown, percentControls, volumeControls, preview,
                MachineryStack.Horizontal(Button(() => L10n.Text(AmountMode ? "start_amount" : Automatic ? "start_mix" : "start_dose"), Mix), Button("help_button", OpenHelp)), status);
            // Put readouts next to their bottles, preserving target/source/module save order.
            var window = MachineHelper.CreateMachineryWindow(true,
                Panel("panel_target", MachineryStack.Vertical(new MachineryIntake(target), targetInfo), "target"),
                Panel("panel_source", MachineryStack.Vertical(new MachineryIntake(source), sourceInfo), "source"),
                Panel("panel_control", controls, "control"),
                Panel("panel_modules", MachineryStack.Vertical(new MachineryIntake(modules), metering, moduleHint), "modules"));
            machine = ItemDirectory.CreateEmptyItem().SetContentWindow(window)
                .SetSpriteAndShapeFromMod(ModEntry.Id, "precision_mixer");
            machine.name = L10n.Text("item_name");
            machine.shortDescription = L10n.Text("item_description");
            machine.flavorText = L10n.Text("item_flavor");
            machine.unitValue = 350;
            machine.SetGameItemType(TypeHelper.MACHINE);
            machine.EnableTag(ContainerHelper.CONTAINER_TAG);
            MachineBlender.SetupChemModuleGrid(modules, machine);
            modules.mayInventoryAddItemFunc = (item, _) => GeneralHelper.IsItemOwned(machine)
                && GeneralHelper.IsItemOwned(item) && item.IsTag(ModuleHelper.MODULE_TYPE_CHEM)
                && item.IsTag(ModuleHelper.MODULE_TAG) && ModuleCount < 4 && item.unitCount == 1;
            modules.onSlotAddItemEndFunc += (_, __, ___) => Refresh();
            modules.onSlotRemoveItemEndFunc += (_, __, ___) => Refresh();
            machine.ModifyTag(LiquidTag, s => s.Enable().SetString(Liquid.LIQUID_WATER));
            machine.ModifyTag(DoseTag, s => s.Enable().SetInt(10000));
            slider.onChanged += value => SetPercent((int)Math.Round(value * 10) * 100);
            target.onSlotAddItemEndFunc += (_, __, ___) => Refresh(target);
            source.onSlotAddItemEndFunc += (_, __, ___) => Refresh(source);
            target.onSlotRemoveItemEndFunc += (_, __, ___) => Refresh(target);
            source.onSlotRemoveItemEndFunc += (_, __, ___) => Refresh(source);
            machine.onLoaded += _ =>
            {
                // Saves restore the old footprint after the factory runs; rebuild it once on load.
                machine.SetSpriteAndShapeFromMod(ModEntry.Id, "precision_mixer");
                slider.SetValue(Percent / 1000f, notify: false);
                Refresh();
            };
            machine.onOneSecondItemFunc += (_, __, ___) => Refresh();
            Refresh();
            return machine;
        }

        private static bool AcceptBottle(GameItem item) => GeneralHelper.IsItemOwned(item)
            && item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) && !item.IsTag(WaterHelper.FILTER_CONTAINER_TAG)
            && !item.IsTag("WINE_CONTAINER_TAG") && WaterFeatureHelper.GetWaterFeature(item) != null;

        private int ModuleCount => modules.childItems.FindAll(item => item.IsTag(ModuleHelper.MODULE_TYPE_CHEM)).Count;
        private int Resolution => MeteredMixPlanner.ResolutionMicroliters(ModuleCount);
        private string DoseStepText => Number(Resolution / 1000.0);
        private static string Deviation(double fraction, int percent) =>
            (fraction * 100 - percent / 1000.0).ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture);

        private bool Automatic => detectorAvailable && machine.IsTag(AutomaticModeTag) && machine.GetTagReadonly(AutomaticModeTag).GetBool();
        private bool AmountMode => Automatic && machine.IsTag(AmountModeTag) && machine.GetTagReadonly(AmountModeTag).GetBool();
        private string VolumeTag => AmountMode ? AmountGoalTag : DoseTag;
        private int VolumeSetting => machine.IsTag(VolumeTag) ? Math.Max(1, machine.GetTagReadonly(VolumeTag).GetInt()) : 10000;

        private void OpenHelp()
        {
            if (CustomUIManager.Instance == null) return;
            CustomUIWindow dialog = null;
            dialog = CustomUIManager.Window(ModEntry.Id + ".help", L10n.Text("help_title"), CustomUIManager.LAYER_PAPER)
                .UseMachineryStyle().SetSize(600, 520)
                .AddLabel(L10n.Text("help_manual"))
                .AddLabel(L10n.Text("help_detector"))
                .AddLabel(L10n.Text("help_dose"))
                .AddLabel(L10n.Text("help_modules"))
                .AddLabel(L10n.Text("help_stock"))
                .AddButton(L10n.Text("help_close"), () => dialog?.Close()).Show();
        }

        private void SelectMode(int index)
        {
            var mode = (Mode)index;
            if (mode != Mode.FixedDose && mode != Mode.Ratio && mode != Mode.TopUp) return;
            if (mode != Mode.FixedDose && !DetectorAccess.HasScanner()) { Refresh(); return; }
            machine.ModifyTag(AmountModeTag, state => state.Enable().SetBool(mode == Mode.TopUp));
            machine.ModifyTag(AutomaticModeTag, state => state.Enable().SetBool(mode != Mode.FixedDose));
            detectorDialog?.Close(); detectorDialog = null;
            Status(null);
            Refresh();
        }

        private void ChangeDose(int direction)
        {
            long value = (long)VolumeSetting + direction * (long)Resolution;
            machine.ModifyTag(VolumeTag, state => state.Enable().SetInt((int)Math.Max(1, Math.Min(int.MaxValue, value))));
            Refresh();
        }

        private void OpenDoseInput()
        {
            if (CustomUIManager.Instance == null) return;
            bool editingGoal = AmountMode;
            string tag = VolumeTag;
            CustomUIWindow dialog = null;
            void Apply()
            {
                Refresh();
                if (tag != VolumeTag || (Automatic && !AmountMode)) { dialog?.Close(); return; }
                if (!ManualDosePlanner.TryParseMilliliters(dialog?.Get("dose")?.GetString(), out int microliters))
                { dialog?.Get("error")?.SetText(L10n.Text("dose_invalid")); return; }
                machine.ModifyTag(tag, state => state.Enable().SetInt(microliters));
                Refresh();
                dialog?.Close();
            }
            dialog = CustomUIManager.Window(ModEntry.Id + ".dose", L10n.Text(editingGoal ? "amount_title" : "dose_title"), CustomUIManager.LAYER_PAPER)
                .UseMachineryStyle().SetSize(440, 240)
                .AddLabel(L10n.Text(editingGoal ? "amount_hint" : "dose_hint"))
                .AddInput("mL", Number(VolumeSetting / 1000.0), id: "dose")
                .AddLabel("", "error").AddButton(L10n.Text("apply"), Apply)
                .AddButton(L10n.Text("cancel"), () => dialog?.Close()).Show();
            if (editingGoal) detectorDialog = dialog;
        }

        private int Percent => machine.IsTag(PercentTag) ? TargetPercent.Clamp(machine.GetTagReadonly(PercentTag).GetInt())
            : machine.IsTag(LegacyPercentTag) ? TargetPercent.FromLegacyTenths(machine.GetTagReadonly(LegacyPercentTag).GetInt()) : 30000;
        private string StepText => TargetPercent.Format(TargetPercent.Step(ModuleCount));
        private string SelectedId => machine.GetTagReadonly(LiquidTag).GetString();
        private int SelectedIndex => Liquid.Liquids.FindIndex(l => l.identifier == SelectedId);

        private void SetPercent(int thousandths)
        {
            machine.ModifyTag(PercentTag, s => s.Enable().SetInt(TargetPercent.Clamp(thousandths)));
            slider.SetValue(Percent / 1000f, notify: false);
            Refresh();
        }

        private void OpenPercentInput()
        {
            Refresh();
            if (CustomUIManager.Instance == null || !Automatic || AmountMode) return;
            string value = TargetPercent.Format(Percent);
            CustomUIWindow dialog = null;
            void Apply()
            {
                Refresh();
                if (!Automatic || AmountMode) { dialog?.Close(); return; }
                string error = TargetPercent.Parse(value, ModuleCount, out int parsed);
                if (error != null)
                {
                    dialog?.Get("error")?.SetText(error == "input_precision"
                        ? L10n.Text("input_precision", StepText) : L10n.Text("input_invalid"));
                    return;
                }
                SetPercent(parsed);
                Status("percent_set", TargetPercent.Format(Percent));
                dialog?.Close();
            }
            dialog = CustomUIManager.Window(ModEntry.Id + ".percent", L10n.Text("input_title"), CustomUIManager.LAYER_PAPER)
                .UseMachineryStyle().SetSize(400, 230)
                .AddLabel(L10n.Text("input_hint", StepText))
                .AddInput(L10n.Text("input_placeholder"), value, id: "percent", onTyping: text => value = text)
                .AddLabel("", "error")
                .AddButton(L10n.Text("apply"), Apply)
                .AddButton(L10n.Text("cancel"), () => dialog?.Close())
                .Show();
            detectorDialog = dialog;
        }

        private void ChangePercent(int delta)
        {
            SetPercent(Percent + delta * TargetPercent.Step(ModuleCount));
        }

        private void SelectLiquid(int index)
        {
            if (!Automatic || !DetectorAccess.HasScanner()) return;
            if (index < 0 || index >= componentChoices.Count) return;
            machine.ModifyTag(LiquidTag, s => s.Enable().SetString(componentChoices[index].identifier));
            Refresh();
        }

        private void RefreshComponents()
        {
            componentChoices.Clear();
            var labels = new List<string>();
            int selected = 0;
            foreach (var liquid in Liquid.Liquids)
            {
                if (liquid.identifier != SelectedId && Amount(target.childItem, liquid) <= 0 && Amount(source.childItem, liquid) <= 0)
                    continue;
                if (liquid.identifier == SelectedId) selected = componentChoices.Count;
                componentChoices.Add(liquid);
                labels.Add(L10n.LiquidName(liquid));
            }
            componentDropdown.SetOptions(labels, selected);
        }

        private static int Amount(GameItem item, Liquid liquid) => item == null ? 0 : item.GetTagReadonly(liquid.currentPart).GetInt();
        private static string Number(double value, string format = "0.###") => value.ToString(format, CultureInfo.InvariantCulture);
        private static void Text(MachineryText text, string value) { if (text.GetText() != value) text.SetText(value); }

        private string BottleInfo(GameItem bottle, Liquid liquid)
        {
            if (bottle == null) return L10n.Text("bottle_missing");
            int total = WaterHelper.GetTotalVolume(bottle);
            if (AmountMode) return L10n.Text("bottle_amount", Number(total / 1000.0), Number(Amount(bottle, liquid) / 1000.0));
            double fraction = total > 0 ? Amount(bottle, liquid) * 100.0 / total : 0;
            return L10n.Text("bottle_info", Number(total / 1000.0), Number(fraction, "0.000"));
        }

        private void Refresh(GameSlotInventory changedBottleSlot = null)
        {
            if (machine == null) return;
            bool hadDetector = detectorAvailable;
            detectorAvailable = DetectorAccess.HasScanner();
            if (!detectorAvailable)
            {
                if (machine.IsTag(AutomaticModeTag) && machine.GetTagReadonly(AutomaticModeTag).GetBool())
                    machine.ModifyTag(AutomaticModeTag, state => state.Enable().SetBool(false));
                if (hadDetector) { detectorDialog?.Close(); detectorDialog = null; Status("detector_required"); }
                componentChoices.Clear();
                componentDropdown.SetOptions(new List<string>(), 0);
            }
            bool automatic = Automatic;
            if (!automatic && (statusKey == "mix_complete" || statusKey == "percent_set" || statusKey == "amount_complete" || statusKey == "amount_noop")) Status(null);
            bool showPercent = automatic && !AmountMode;
            bool layoutChanged = hadDetector != detectorAvailable || componentDropdown.handler.gameObject.activeSelf != automatic
                || percentControls.handler.gameObject.activeSelf != showPercent;
            componentDropdown.handler.gameObject.SetActive(automatic);
            percentControls.handler.gameObject.SetActive(showPercent);
            volumeControls.handler.gameObject.SetActive(!automatic || AmountMode);
            var modes = new List<string> { L10n.Text("mode_manual") };
            if (detectorAvailable) { modes.Add(L10n.Text("mode_auto")); modes.Add(L10n.Text("mode_amount")); }
            modeDropdown.SetOptions(modes, (int)(AmountMode ? Mode.TopUp : automatic ? Mode.Ratio : Mode.FixedDose));
            modeDropdown.SetInteractable(detectorAvailable);
            modeLockHint.handler.gameObject.SetActive(!detectorAvailable);
            if (!detectorAvailable) Text(modeLockHint, L10n.Text("switch_locked"));
            controls.Validate();
            string sprite = MixerSprite.Key(target.childItem != null, source.childItem != null);
            if (machine.spritePath != sprite)
            {
                // Refresh only the displayed art: all variants share the same 4x4 shape.
                machine.useSpriteFromMod = true;
                machine.SetSpriteQuick(ModEntry.Id, sprite);
            }
            foreach (var update in refreshLabels) update();
            if (automatic) RefreshComponents();
            Text(metering, L10n.Text("metering", ModuleCount, Number(Resolution / 1000.0)));
            Text(moduleHint, L10n.Text("module_hint"));
            machine.name = L10n.Text("item_name");
            machine.shortDescription = L10n.Text("item_description");
            machine.flavorText = L10n.Text("item_flavor");
            if (statusKey != null) Text(status, L10n.Text(statusKey, statusArgs));
            RefreshPreview(automatic);
            if (layoutChanged || changedBottleSlot != null)
            {
                // End callbacks see the new item, but the slot may still report its old size.
                // The intake measures that cached size; it does not validate inventory children.
                changedBottleSlot?.Validate();
                // Drop the previous row allocation before measuring the updated content.
                var row = (MachineryPanelRow)machine.contentWindow.childElement;
                foreach (var panel in row.Panels) MeasureContent(panel);
                row.Validate();
            }
        }

        private static void MeasureContent(PixelElement element)
        {
            if (element is MachineryPanel panel) MeasureContent(panel.content);
            if (element is MachineryStack stack)
                foreach (var child in stack.elements) MeasureContent(child);
            if (element is MachineryPanel || element is MachineryStack || element is MachineryIntake || element is MachineryText)
                element.ResizePixels(0, 0);
        }

        private void RefreshPreview(bool automatic)
        {
            int index = SelectedIndex;
            if (!automatic)
            {
                Text(targetInfo, ManualBottleInfo(target.childItem));
                Text(sourceInfo, ManualBottleInfo(source.childItem));
                if (TryManualPlan(out int dose, out string failure))
                    Text(preview, L10n.Text("manual_preview", Number(dose / 1000.0)));
                else Text(preview, failure);
                return;
            }
            if (index < 0) { Text(targetInfo, ""); Text(sourceInfo, ""); Text(preview, L10n.Text("select_component")); return; }
            Liquid liquid = Liquid.Liquids[index];
            Text(targetInfo, BottleInfo(target.childItem, liquid));
            Text(sourceInfo, BottleInfo(source.childItem, liquid));
            if (AmountMode)
            {
                if (!TryPlan(out int add, out _, out string error)) Text(preview, error);
                else Text(preview, add == 0 ? L10n.Text("amount_noop") : L10n.Text("amount_preview", Number(add / 1000.0), Number(VolumeSetting / 1000.0)));
                return;
            }
            if (TryPlan(out int amount, out double fraction, out string reason))
                Text(preview, amount == 0 ? L10n.Text("preview_noop") : L10n.Text("preview_transfer", Number(amount / 1000.0), Number(fraction * 100, "0.000"), Deviation(fraction, Percent)));
            else Text(preview, reason);
        }

        private static string ManualBottleInfo(GameItem bottle) => bottle == null
            ? L10n.Text("bottle_missing")
            : L10n.Text("bottle_volume", Number(WaterHelper.GetTotalVolume(bottle) / 1000.0));

        private bool TryManualPlan(out int amount, out string reason)
        {
            amount = 0; reason = L10n.Text("missing_bottles");
            GameItem t = target.childItem, s = source.childItem;
            if (t == null || s == null) return false;
            if (!AcceptBottle(t) || !AcceptBottle(s) || ReferenceEquals(t, s))
            { reason = L10n.Text("unsupported_bottle"); return false; }
            var plan = ManualDosePlanner.Plan(WaterHelper.GetTotalVolume(t), WaterHelper.GetTotalCapacity(t),
                WaterHelper.GetTotalVolume(s), VolumeSetting, ModuleCount);
            if (!plan.Success)
            {
                switch (plan.Failure)
                {
                    case ManualDoseFailure.EmptySource: reason = L10n.Text("empty_source"); break;
                    case ManualDoseFailure.BelowResolution: reason = L10n.Text("dose_too_small"); break;
                    case ManualDoseFailure.InsufficientSource: reason = L10n.Text("insufficient_source"); break;
                    case ManualDoseFailure.InsufficientCapacity: reason = L10n.Text("insufficient_capacity"); break;
                    default: reason = L10n.Text("dose_invalid"); break;
                }
                return false;
            }
            amount = plan.Amount;
            return true;
        }

        private bool TryPlan(out int amount, out double fraction, out string reason)
        {
            amount = 0; fraction = 0; reason = L10n.Text("detector_required");
            if (!Automatic || !DetectorAccess.HasScanner()) return false;
            reason = L10n.Text("missing_bottles");
            GameItem t = target.childItem, s = source.childItem;
            int index = SelectedIndex;
            if (t == null || index < 0) return false;
            if (!AcceptBottle(t) || (s != null && (!AcceptBottle(s) || ReferenceEquals(t, s))))
            { reason = L10n.Text("unsupported_bottle"); return false; }
            int total = WaterHelper.GetTotalVolume(t);
            int sourceTotal = s == null ? 0 : WaterHelper.GetTotalVolume(s);
            int[] parts = s == null ? Array.Empty<int>() : WaterHelper.GetLiquidParts(s);
            int current = Amount(t, Liquid.Liquids[index]);
            int capacity = WaterHelper.GetTotalCapacity(t);
            if (AmountMode)
            {
                if (total < 0 || current < 0 || current > total || total > capacity) { reason = L10n.Text("invalid_bottle"); return false; }
                if (current < VolumeSetting && sourceTotal == 0) { reason = L10n.Text("empty_source"); return false; }
                string error = ComponentAmountPlanner.Plan(current, VolumeSetting, capacity - total, sourceTotal,
                    s == null ? 0 : parts[index], Resolution, volume => WaterHelper.SplitProportionally(parts, volume)[index], out amount);
                if (error != null) reason = L10n.Text(error);
                return error == null;
            }
            var plan = MeteredMixPlanner.Plan(total, current, capacity,
                sourceTotal, Amount(s, Liquid.Liquids[index]), Percent / 1000.0, ModuleCount,
                volume => WaterHelper.SplitProportionally(parts, volume)[index]);
            if (!plan.Success)
            {
                reason = plan.Failure == MixFailure.PrecisionLimit && Resolution > 1
                    ? L10n.Text("metering_limit") : FailureText(plan.Failure);
                return false;
            }
            amount = plan.TransferMicroliters;
            fraction = plan.PredictedFraction;
            return true;
        }

        private void Mix()
        {
            bool requestedAnalysis = Automatic;
            Refresh();
            if (requestedAnalysis && !Automatic) { Status("detector_required"); return; }
            if (!GeneralHelper.IsItemOwned(machine)) { Status("buy_first"); return; }
            bool automatic = Automatic;
            int amount;
            string reason;
            if (automatic)
            {
                if (!TryPlan(out amount, out _, out reason)) { Status("operation_failed"); return; }
                if (amount == 0) { Status(AmountMode ? "amount_noop" : "noop_status"); return; }
            }
            else if (!TryManualPlan(out amount, out reason)) { Status("operation_failed"); return; }
            GameItem t = target.childItem, s = source.childItem;
            bool wasEmpty = WaterHelper.IsEmpty(t);
            int[] beforeTarget = WaterHelper.GetLiquidParts(t);
            int[] beforeSource = WaterHelper.GetLiquidParts(s);
            int[] moved = WaterHelper.SplitProportionally(beforeSource, amount);
            ChemicalHelper.HandleReceiveLiquidTemp(t, amount, s);
            for (int i = 0; i < moved.Length; i++)
            {
                if (moved[i] == 0) continue;
                int newTarget = beforeTarget[i] + moved[i], newSource = beforeSource[i] - moved[i];
                string tag = Liquid.Liquids[i].currentPart;
                t.ModifyTag(tag, state => state.Enable().SetInt(newTarget), skipValidate: true);
                s.ModifyTag(tag, state => state.Enable().SetInt(newSource), skipValidate: true);
            }
            WaterFeatureHelper.OnLiquidContainerPourInto(t, s, wasEmpty);
            WaterFeatureHelper.OnLiquidContainerPourOutOf(s);
            WaterHelper.UpdateContainerGoodType(t);
            WaterHelper.UpdateContainerGoodType(s);
            WaterHelper.ResetLastScanResult(t);
            WaterHelper.ResetLastScanResult(s);
            t.Validate();
            s.Validate();
            Refresh();
            if (!automatic || !Automatic)
            { Status("manual_complete", Number(amount / 1000.0)); return; }
            if (AmountMode)
            {
                Status("amount_complete", Number(amount / 1000.0), Number(Amount(t, Liquid.Liquids[SelectedIndex]) / 1000.0));
                return;
            }
            int total = WaterHelper.GetTotalVolume(t);
            double actual = Amount(t, Liquid.Liquids[SelectedIndex]) * 100.0 / total;
            Status("mix_complete", Number(amount / 1000.0), Number(actual, "0.000"), Deviation(actual / 100, Percent));
        }

        private static string FailureText(MixFailure failure)
        {
            switch (failure)
            {
                case MixFailure.EmptyTarget: return L10n.Text("empty_target");
                case MixFailure.EmptySource: return L10n.Text("empty_source");
                case MixFailure.Unreachable: return L10n.Text("unreachable");
                case MixFailure.InsufficientSource: return L10n.Text("insufficient_source");
                case MixFailure.InsufficientCapacity: return L10n.Text("insufficient_capacity");
                case MixFailure.PrecisionLimit: return L10n.Text("precision_limit");
                default: return L10n.Text("invalid_bottle");
            }
        }
    }
}

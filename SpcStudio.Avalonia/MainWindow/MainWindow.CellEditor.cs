using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using SpcStudio.Controls;
using SpcStudio.Model;
using SpcStudio.Theme;

namespace SpcStudio;

// The lane cell editor laid over the lanes: opening it over a region or an echo run, what each of its fields writes, and where it stands.
public partial class MainWindow
{
    private const string FadeToWord = "Fade To";
    private const string EchoLeftFadeToWord = "Fade To Left";

    private static readonly string[] CellFadeToWords = [FadeToWord, EchoLeftFadeToWord];
    private bool _doesCellFade;
    private bool _isUpdatingCell;
    private bool _areCellLabelsSized;

    // The word at the left of the value row on each lane that shows one.
    private (ChangeLane Lane, string Word)[] CellValueWords
    {
        get
        {
            return [(Tempos, SettingLabels.Tempo),
                (Volumes, "Volume"),
                (EchoVolumes, "Left"),
                (EchoUnits, SettingLabels.EchoDelay),
                (Pans, SettingLabels.Pan),
                (ChannelVolumes, SettingLabels.ChannelVolume)];
        }
    }

    // Whether a drop-down anywhere in the editor has its list open.
    private bool IsCellDropDownOpen
    {
        get
        {
            return CellEditor.GetLogicalDescendants().OfType<ComboBox>().Any(box => box.IsDropDownOpen);
        }
    }

    // The surround pair the drop-down has picked.
    private SnesSurround CellSurroundPairPicked
    {
        get
        {
            return SurroundField.PairAt(CellSurroundBox.SelectedIndex);
        }
    }

    // Opens the editor over the cell a lane selected, or closes it where the selection has gone.
    private void OnCellSelected(ChangeLane lane, int? tick)
    {
        if (ReferenceEquals(lane, EchoUnits))
        {
            ShowEchoUnitCell(tick);
            return;
        }

        ShowRegionCell(lane, tick);
    }

    // Opens the editor over a region: its value, its fade, and the surround pair or the right side where the lane has one.
    private void ShowRegionCell(ChangeLane lane, int? tick)
    {
        if (tick is not int at || ValueEditorOpensOn(lane, at) is not int value)
        {
            CloseCell();
            return;
        }

        TakeCell(lane, at);
        var fade = lane.FadeAt(at);
        FlagGuard.RunWithFlagSet(ref _isUpdatingCell, () =>
        {
            foreach (var slider in new[] { CellSlider, CellRightSlider, CellFadeToSlider, CellFadeToRightSlider })
            {
                SliderField.SetRail(slider, lane.ShownRange);
            }

            ShowCellValueBoxesFor(lane);
            CellBox.Text = FieldInput.TextOf(lane.ShownValueOf(value));
            CellFadeToBox.Text = FieldInput.TextOf(lane.ShownValueOf(fade?.To ?? value));
        });

        _doesCellFade = fade is not null;
        ShowCellFade(lane);
        ShowCellLabels(lane);

        bool isPan = ReferenceEquals(lane, Pans);
        bool isEchoVolume = ReferenceEquals(lane, EchoVolumes);
        var shownRows = new List<Control> { CellValueRow };
        if (isPan)
        {
            shownRows.Add(CellSurroundRow);
        }

        if (isEchoVolume)
        {
            shownRows.Add(CellRightRow);
        }

        ShowOnlyCellRows(shownRows);
        if (isPan)
        {
            FlagGuard.RunWithFlagSet(ref _isUpdatingCell, () => CellSurroundBox.SelectedIndex = SurroundField.IndexOf(SurroundPairInSongAt(at)));
        }

        if (isEchoVolume)
        {
            ShowEchoRightSide(at);
        }

        OpenCellEditor();
    }

    // Writes the echo volume's right side and where its ramp lands into their two boxes.
    private void ShowEchoRightSide(int tick)
    {
        var rightChange = _song.EchoChangeAt(EchoSetting.VolumeRight, tick);
        int rightLevelAtTick = tick == 0 || rightChange is null ? _song.BaseEchoVolume(EchoSetting.VolumeRight) : rightChange.Value.Value;
        int rightRampEndLevel = rightChange is { Fades: true } fading ? fading.FadeTo : ChangeMap.ForEcho(_song, EchoSetting.VolumeRight).InForceAt(tick);
        FlagGuard.RunWithFlagSet(ref _isUpdatingCell, () =>
        {
            CellRight.Text = FieldInput.TextOf(EchoVolumes.ShownValueOf(rightLevelAtTick));
            CellFadeToRight.Text = FieldInput.TextOf(EchoVolumes.ShownValueOf(rightRampEndLevel));
        });
    }

    // Opens the editor over an echo run: its delay, its feedback, and the coefficients of the filter it names.
    private void ShowEchoUnitCell(int? tick)
    {
        if (tick is not int at || _song.EchoRunAt(at) is not { } run)
        {
            CloseCell();
            return;
        }

        TakeCell(EchoUnits, at);
        _doesCellFade = false;
        ShowCellLabels(EchoUnits);
        ShowCellFade(EchoUnits);
        ShowOnlyCellRows([CellValueRow, CellFeedbackRow, CellFilterRow]);
        FlagGuard.RunWithFlagSet(ref _isUpdatingCell, () =>
        {
            SliderField.SetRail(CellSlider, EchoUnits.ShownRange);
            ShowCellValueBoxesFor(EchoUnits);
            CellBox.Text = FieldInput.TextOf(run.State.Delay);
            CellFeedback.Text = FieldInput.TextOf(SnesEcho.ShownValueOf(EchoSetting.Feedback, run.State.Feedback));
            CellFilter.Show(_song.FilterCoefficients(run.State.Filter), null);
        });

        OpenCellEditor();
    }

    // Puts the editor on a lane's cell, closing it first where it stood on another lane.
    private void TakeCell(ChangeLane lane, int tick)
    {
        if (!ReferenceEquals(_cellLane, lane))
        {
            CloseCell();
        }

        _cellLane = lane;
        _cellTick = tick;
    }

    // Has the value box and the destination box take a minus sign and a fourth character where a lane shows values below zero, and only digits
    // otherwise.
    private void ShowCellValueBoxesFor(ChangeLane lane)
    {
        bool isSigned = lane.ShownRange.ReachesBelowZero;
        foreach (var box in new[] { CellBox, CellFadeToBox })
        {
            box.Classes.Set(ThemeClasses.NumericField, !isSigned);
            box.Classes.Set(ThemeClasses.SignedField, isSigned);
            box.Classes.Set(ThemeClasses.FourCharacterField, isSigned);
        }
    }

    // Shows the given rows of the editor and hides its others.
    private void ShowOnlyCellRows(IReadOnlyCollection<Control> shownRows)
    {
        foreach (var row in new Control[] { CellValueRow, CellRightRow, CellSurroundRow, CellFeedbackRow, CellFilterRow })
        {
            row.IsVisible = shownRows.Contains(row);
        }
    }

    // Shows the editor, puts it over its cell and gives its value field the focus where the editor is to take it.
    private void OpenCellEditor()
    {
        CellEditor.IsVisible = true;
        PlaceCellEditor();
        if (_doesCellTakeFocus)
        {
            FieldInput.FocusField(CellBox);
        }
    }

    // Writes one of the three settings of the echo run covering a tick.
    private void ApplyEchoRunSetting(int tick, EchoSetting setting, int value, Control? source)
    {
        if (_song.EchoRunAt(tick) is not { } run)
        {
            return;
        }

        ApplyLaneEdit(EchoUnits, source, () =>
        {
            _song.EditEchoRun([run.StartTick], [run with { State = run.State.With(setting, value) }]);
            _song.CompactFilters();
        });
        EchoUnits.Refresh();
    }

    // The index of the filter a set of coefficient boxes describes, adding it to the song's table where it is new, or null where a box holds no byte.
    private int? FilterIndexIn(FilterFields filterFields)
    {
        return filterFields.Coefficients is long coefficients ? _song.FilterIndexFor(coefficients) : null;
    }

    // The value the editor opens on at a lane's tick: the region's on a lane drawn as regions, the change's otherwise.
    private static int? ValueEditorOpensOn(ChangeLane lane, int tick)
    {
        return lane.IsDrawnAsRegions ? lane.RegionValue(tick) : lane.ChangeValueAt(tick);
    }

    // Writes the lane's own words at the left of the value row and the destination row.
    private void ShowCellLabels(ChangeLane lane)
    {
        CellValueRow.Label = CellValueWords.FirstOrDefault(entry => ReferenceEquals(entry.Lane, lane)).Word;
        CellFadeToRow.Label = ReferenceEquals(lane, EchoVolumes) ? EchoLeftFadeToWord : FadeToWord;
    }

    // Gives every label in the editor the width of the widest word it can show on any lane, plus the gap between two controls, the first time it opens.
    private void SizeCellLabels()
    {
        if (_areCellLabelsSized)
        {
            return;
        }

        var editorLabels = CellEditor.GetLogicalDescendants().OfType<TextBlock>().Where(block => block.Classes.Contains(ThemeClasses.FieldLabel)).ToArray();
        if (editorLabels.Length == 0)
        {
            return;
        }

        var wordsAnyLabelCanShow = editorLabels.Select(block => block.Text ?? "").Concat(CellValueWords.Select(entry => entry.Word)).Concat(CellFadeToWords);
        double width = AppFonts.WidestUiTextWidth(wordsAnyLabelCanShow, editorLabels[0].FontSize) + Space.Px8;
        foreach (var label in editorLabels)
        {
            label.Width = width;
        }

        _areCellLabelsSized = true;
    }

    // The value the echo volume's right side opens the next region on, or null where the region at a tick is the last.
    private int? NextEchoRightRegionValue(int tick)
    {
        return EchoRightRegionValueBeside(tick, 1);
    }

    // The value a right-click puts the echo volume's right side back at, as it is shown: the region before it's, and the default for the first region.
    private int EchoRightResetValue(int tick)
    {
        return EchoVolumes.ShownValueOf(EchoRightRegionValueBeside(tick, -1) ?? SnesEcho.Default(EchoSetting.VolumeRight));
    }

    // The value the echo volume's right side opens a region on some regions along from the one starting at a tick, or null where there is none.
    private int? EchoRightRegionValueBeside(int tick, int regionsAlong)
    {
        var regions = LaneRegions.EchoVolume(_song).ToList();
        int index = regions.FindIndex(region => region.Left.Start == tick);
        if (index < 0)
        {
            return null;
        }

        int besideIndex = index + regionsAlong;
        return besideIndex >= 0 && besideIndex < regions.Count ? regions[besideIndex].Right.Value : null;
    }

    // The value a right-click puts the editor's first row back at, as it is shown: the echo run's default delay, or what the region's lane resets it to.
    private int? CellValueResetValue()
    {
        if (_cellLane is not { } lane)
        {
            return null;
        }

        return ReferenceEquals(lane, EchoUnits) ? SnesEcho.Default(EchoSetting.Delay) : lane.ShownValueOf(lane.RegionResetValue(_cellTick));
    }

    // The value a field in the lane's shown range holds, as it is shown, or null where it holds none.
    private int? CellLaneValueIn(TextBox box)
    {
        return _cellLane is { } lane && FieldInput.TryReadSigned(box.Text, lane.ShownRange, out int value) ? value : null;
    }

    // The value the lane holds for what a field in the lane's shown range says, or null where it says nothing the lane can hold.
    private int? CellLaneHeldValueIn(TextBox box)
    {
        return _cellLane is { } lane && CellLaneValueIn(box) is int shownValue ? lane.HeldValueOf(shownValue) : null;
    }

    // Lays out the editor's fade half for a lane: the button where the lane can fade, and the destination rows while the region fades.
    private void ShowCellFade(ChangeLane lane)
    {
        bool canFade = lane.IsDrawnAsRegions && lane.CanFade;
        CellFadeToggle.IsVisible = canFade;
        CellFadeToRow.IsVisible = canFade && _doesCellFade;
        CellFadeToRightRow.IsVisible = ReferenceEquals(lane, EchoVolumes) && CellFadeToRow.IsVisible;
        (CellFadeToggleIcon.Data, string fadeTooltip) = _doesCellFade ? (AppIcons.TrendingNeutral, Tooltips.RemoveFade) : (AppIcons.TrendingUp, Tooltips.ApplyFade);
        ToolTip.SetTip(CellFadeToggle, fadeTooltip);
    }

    // Turns a flat region into a fade up to the region after it, or a fading one back into a flat region.
    private void OnCellFadeToggled(object? sender, RoutedEventArgs e)
    {
        if (_cellLane is not { IsDrawnAsRegions: true } lane)
        {
            return;
        }

        _doesCellFade = !_doesCellFade;
        if (_doesCellFade)
        {
            ShowFadeLandingOnNextRegion(lane);
        }

        ShowCellFade(lane);
        PlaceCellEditor();
        ApplyCell(sender!);
        PressFocusedField.Focus(_doesCellFade ? CellFadeToBox : CellBox);
    }

    // Writes the destination boxes of a fade just turned on, at what the next region opens on or where the region starts.
    private void ShowFadeLandingOnNextRegion(ChangeLane lane)
    {
        FlagGuard.RunWithFlagSet(ref _isUpdatingCell, () =>
        {
            CellFadeToBox.Text = lane.NextRegionValue(_cellTick) is int lands ? FieldInput.TextOf(lane.ShownValueOf(lands)) : CellBox.Text;
            if (ReferenceEquals(lane, EchoVolumes))
            {
                CellFadeToRight.Text = NextEchoRightRegionValue(_cellTick) is int rightLands ? FieldInput.TextOf(lane.ShownValueOf(rightLands)) : CellRight.Text;
            }
        });
    }

    // Puts the editor just above the selected cell, held inside the visible strip of the lanes.
    private void PlaceCellEditor()
    {
        if (_cellLane is not { } lane)
        {
            return;
        }

        var cellTopCenter = lane.CellTopCenter(_cellDragTick ?? _cellTick) * lane.TransformToVisual(EditorLayer)!.Value;
        SizeCellLabels();
        if (!IsCellDropDownOpen)
        {
            CellEditor.Width = double.NaN;
            CellEditor.Measure(Size.Infinity);
            CellEditor.Width = CellEditor.DesiredSize.Width;
        }

        CellEditor.Measure(Size.Infinity);
        var size = CellEditor.DesiredSize;
        Canvas.SetLeft(CellEditor, LeftClampedToLanes(cellTopCenter.X - size.Width / 2, size.Width));
        Canvas.SetTop(CellEditor, cellTopCenter.Y - size.Height - Space.Px10);
    }

    // The editor's left edge, centered on its cell where it fits and pushed in at either end of the lanes' visible strip where it does not.
    private double LeftClampedToLanes(double left, double width)
    {
        if (LaneScroll.TranslatePoint(default, EditorLayer) is not { } origin)
        {
            return left;
        }

        double min = origin.X;
        double max = origin.X + LaneScroll.Viewport.Width - width;
        return max <= min ? min : Math.Clamp(left, min, max);
    }

    // Closes the editor and drops the lane's selection with it, unless a restore is holding it open.
    private void CloseCell()
    {
        if (_isKeepingCell)
        {
            return;
        }

        _cellLane?.ClearSelectionSilently();
        _cellLane = null;
        _cellDragTick = null;
        CellEditor.IsVisible = false;
    }

    // Writes every field of a region's cell into the song at once, or nothing where any of them is out of the lane's range.
    private void ApplyCell(object source)
    {
        if (_isUpdatingCell || _cellLane is not { } lane)
        {
            return;
        }

        bool isEchoVolume = ReferenceEquals(lane, EchoVolumes);
        int? readValue = CellLaneHeldValueIn(CellBox);
        int? readFadeTo = _doesCellFade ? CellLaneHeldValueIn(CellFadeToBox) : NoFadeDestination;
        int? right = isEchoVolume ? CellLaneHeldValueIn(CellRight) : null;
        int? readFadeToRight = isEchoVolume && _doesCellFade ? CellLaneHeldValueIn(CellFadeToRight) : NoFadeDestination;
        if (readValue is not int value || readFadeTo is not int fadeTo || readFadeToRight is not int fadeToRight || isEchoVolume && right is null)
        {
            return;
        }

        int fadeTicks = _doesCellFade ? SnesFade.MinFadeTicks : SnesFade.NoFade;
        if (ReferenceEquals(lane, EchoUnits))
        {
            ApplyEchoRunSetting(_cellTick, EchoSetting.Delay, value, source as Control);
            return;
        }

        int tick = _cellTick;
        var surround = CellSurroundPairPicked;
        ApplyLaneEdit(lane, source, () => SetChange(lane, tick, value, fadeTicks, fadeTo, surround, right, fadeToRight));
        lane.Refresh();
    }

    // Writes the surround pair picked, unless it is the pair the cell already holds.
    private void OnCellSurroundChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (CellSurroundPairPicked == SurroundPairInSongAt(_cellTick))
        {
            return;
        }

        ApplyCell(sender!);
    }

    // The surround pair the pan lane holds at a tick: the channel's base pair at the first region.
    private SnesSurround SurroundPairInSongAt(int tick)
    {
        return tick == 0 ? _song.BaseSurround(Pans.Channel) : _song.PanChangeAt(Pans.Channel, tick)?.Surround ?? SnesSurround.None;
    }

    // Points the echo run at the filter the coefficient boxes describe, as they are typed.
    private void OnCellFilterTyped(TextBox box)
    {
        if (_isUpdatingCell || !ReferenceEquals(_cellLane, EchoUnits) || FilterIndexIn(CellFilter) is not int filterIndex)
        {
            return;
        }

        ApplyEchoRunSetting(_cellTick, EchoSetting.Filter, filterIndex, box);
    }

    // Writes the echo volume's right side or where its ramp lands, as the whole divider.
    private void OnCellEchoRightChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isUpdatingCell || !ReferenceEquals(_cellLane, EchoVolumes))
        {
            return;
        }

        ApplyCell(CellBox);
    }

    // Writes the echo run's feedback as it is typed.
    private void OnCellFeedbackChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isUpdatingCell || !ReferenceEquals(_cellLane, EchoUnits))
        {
            return;
        }

        if (!FieldInput.TryReadSigned(CellFeedback.Text, SnesEcho.ShownRange(EchoSetting.Feedback), out int shownFeedback))
        {
            return;
        }

        ApplyEchoRunSetting(_cellTick, EchoSetting.Feedback, SnesEcho.HeldValueOf(EchoSetting.Feedback, shownFeedback), CellFeedback);
    }

    // Writes the cell's value as it is typed.
    private void OnCellChanged(object? sender, TextChangedEventArgs e)
    {
        ApplyCell(CellBox);
    }

    // Writes where the cell's fade lands as it is typed.
    private void OnCellFadeToChanged(object? sender, TextChangedEventArgs e)
    {
        ApplyCell(CellFadeToBox);
    }

    // Steps one of the boxes whose range is the lane's shown range.
    private void OnCellLaneValueKeyDown(object? sender, KeyEventArgs e)
    {
        if (_cellLane is { } lane)
        {
            StepCellBox(e, (TextBox)sender!, lane.ShownRange);
        }
    }

    // Steps the echo run's feedback box.
    private void OnCellFeedbackKeyDown(object? sender, KeyEventArgs e)
    {
        StepCellBox(e, CellFeedback, SnesEcho.ShownRange(EchoSetting.Feedback));
    }

    // Steps one of the editor's boxes from what the box says, held to a range.
    private void StepCellBox(KeyEventArgs e, TextBox box, ValueRange range)
    {
        int step = FieldSteps.StepOf(e);
        if (_cellLane is null || step == 0 || range.Max < range.Min || !FieldInput.TryReadSigned(box.Text, range, out int current))
        {
            return;
        }

        FieldInput.WriteStepped(box, current, step, range);
        e.Handled = true;
    }

    // Closes the editor on Enter or Escape, from whichever of its controls has the focus, Escape deselecting its unit too.
    private void OnCellEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (_cellLane is null || IsCellDropDownOpen || e.Key is not (Key.Enter or Key.Escape))
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            DeselectOnEscape();
        }
        else
        {
            CloseCell();
        }

        e.Handled = true;
    }

    // Closes the editor where the focus has left it for anything but one of its own controls or an open drop-down list.
    private void OnCellLostFocus(object? sender, RoutedEventArgs e)
    {
        if (IsCellDropDownOpen)
        {
            return;
        }

        if (FocusManager?.GetFocusedElement() is Visual next && CellEditor.IsVisualAncestorOf(next))
        {
            return;
        }

        CloseCell();
    }

    // Puts every numeric box of the cell editor but the coefficient boxes, which wire themselves, behind its arrow keys, its wheel and its right-click,
    // ties each slider to its field, and hooks up the coefficient boxes' typing and the editor's own keys.
    private void WireCellEditorFields()
    {
        foreach (var box in new[] { CellBox, CellFadeToBox, CellRight, CellFadeToRight })
        {
            FieldSteps.OnKeys(box, OnCellLaneValueKeyDown);
        }

        FieldSteps.OnKeys(CellFeedback, OnCellFeedbackKeyDown);
        CellFilter.Typed += OnCellFilterTyped;
        SliderField.Tie(CellSlider, CellBox, FieldInput.ByteRange);
        SliderField.Tie(CellRightSlider, CellRight, FieldInput.ByteRange);
        SliderField.Tie(CellFadeToSlider, CellFadeToBox, FieldInput.ByteRange);
        SliderField.Tie(CellFadeToRightSlider, CellFadeToRight, FieldInput.ByteRange);
        SliderField.Tie(CellFeedbackSlider, CellFeedback, SnesEcho.ShownRange(EchoSetting.Feedback));
        WireCellEditorResets();
        CellEditor.AddHandler(KeyDownEvent, OnCellEditorKeyDown, RoutingStrategies.Tunnel);
    }

    // Gives every field of the cell editor but the coefficient boxes the value a right-click puts it back at: a fade's destination the value it fades
    // from, the echo run's feedback its default, and a region's value what its lane resets it to.
    private void WireCellEditorResets()
    {
        FieldResets.ResetsTo(CellBox, CellValueResetValue);
        FieldResets.ResetsTo(CellFadeToBox, () => CellLaneValueIn(CellBox));
        FieldResets.ResetsTo(CellRight, () => EchoRightResetValue(_cellTick));
        FieldResets.ResetsTo(CellFadeToRight, () => CellLaneValueIn(CellRight));
        FieldResets.ResetsTo(CellFeedback, () => SnesEcho.ShownValueOf(EchoSetting.Feedback, SnesEcho.Default(EchoSetting.Feedback)));
    }
}

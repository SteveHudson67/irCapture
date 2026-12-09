using IrCapture.Core.Settings;

namespace IrCapture.WinForms;

/// <summary>Edits the rarely changed options so the main window can stay simple.</summary>
internal sealed class SettingsDialog : Form
{
    private readonly AppSettings _current;
    private readonly NumericUpDown _gap = new() { Minimum = 20, Maximum = 2000, Increment = 10, Width = 100 };
    private readonly NumericUpDown _presses = new() { Minimum = 1, Maximum = 10, Width = 100 };
    private readonly NumericUpDown _baud = new() { Minimum = 300, Maximum = 3000000, Increment = 100, Width = 100 };
    private readonly NumericUpDown _baseIndent = new() { Minimum = 0, Maximum = 16, Width = 100 };
    private readonly NumericUpDown _indentSize = new() { Minimum = 1, Maximum = 8, Width = 100 };
    private readonly CheckBox _comments = new() { Text = "Include header comments in the YAML", AutoSize = true };
    private readonly TextBox _preference = new() { Width = 280 };
    private readonly ToolTip _tips = new();

    public SettingsDialog(AppSettings current)
    {
        _current = current;
        Result = current;

        Text = "Settings";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(520, 360);

        var table = new TableLayoutPanel
        {
            Location = new Point(12, 12),
            Size = new Size(496, 290),
            ColumnCount = 2,
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        AddRow(table, "Press gap (ms)", _gap,
            "Silence that ends a press. A held button repeats faster than this, so it still counts as one press.");
        AddRow(table, "Identical presses needed", _presses,
            "How many times you press a button before it asks for a name.");
        AddRow(table, "Baud rate", _baud,
            "Serial speed. The XIAO ESP32-C6's USB port ignores it, but other boards need it to match.");
        AddRow(table, "YAML base indent", _baseIndent,
            "Spaces before each list entry. 2 pastes correctly under a top-level \"button:\" key.");
        AddRow(table, "YAML indent size", _indentSize,
            "Spaces per nesting level inside each entry.");
        AddRow(table, string.Empty, _comments, "Adds two comment lines at the top of the YAML.");
        AddRow(table, "Protocol preference", _preference,
            "Comma-separated order in which protocols are listed when several decode on every press.");

        var reset = new Button { Text = "Defaults", Location = new Point(12, 316), Size = new Size(90, 30) };
        var ok = new Button { Text = "OK", Location = new Point(324, 316), Size = new Size(90, 30) };
        var cancel = new Button
        {
            Text = "Cancel",
            Location = new Point(420, 316),
            Size = new Size(90, 30),
            DialogResult = DialogResult.Cancel,
        };

        reset.Click += (_, _) => LoadValues(new AppSettings());
        ok.Click += (_, _) =>
        {
            Result = Build();
            DialogResult = DialogResult.OK;
        };

        AcceptButton = ok;
        CancelButton = cancel;
        Controls.Add(table);
        Controls.AddRange(new Control[] { reset, ok, cancel });

        LoadValues(current);
    }

    /// <summary>The edited settings, valid after the dialog returns OK.</summary>
    public AppSettings Result { get; private set; }

    private void AddRow(TableLayoutPanel table, string label, Control control, string tip)
    {
        var row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        table.Controls.Add(
            new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 8, 3, 3) },
            0,
            row);
        control.Anchor = AnchorStyles.Left;
        table.Controls.Add(control, 1, row);
        _tips.SetToolTip(control, tip);
    }

    private void LoadValues(AppSettings s)
    {
        _gap.Value = Math.Clamp(s.PressGapMs, 20, 2000);
        _presses.Value = Math.Clamp(s.RequiredPresses, 1, 10);
        _baud.Value = Math.Clamp(s.BaudRate, 300, 3000000);
        _baseIndent.Value = Math.Clamp(s.YamlBaseIndent, 0, 16);
        _indentSize.Value = Math.Clamp(s.YamlIndentSize, 1, 8);
        _comments.Checked = s.YamlIncludeComments;
        _preference.Text = string.Join(", ", s.ProtocolPreference);
    }

    private AppSettings Build() => new AppSettings
    {
        PressGapMs = (int)_gap.Value,
        RequiredPresses = (int)_presses.Value,
        BaudRate = (int)_baud.Value,
        YamlBaseIndent = (int)_baseIndent.Value,
        YamlIndentSize = (int)_indentSize.Value,
        YamlIncludeComments = _comments.Checked,
        ProtocolPreference = _preference.Text
            .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList(),
        LastProjectPath = _current.LastProjectPath,
        LastPortName = _current.LastPortName,
    }.Normalize();
}

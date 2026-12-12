using IrCapture.Core.Model;
using IrCapture.Core.Parsing;

namespace IrCapture.WinForms;

/// <summary>Adds a button by typing its code, for hidden codes that no physical button sends.</summary>
internal sealed class AddButtonDialog : Form
{
    private readonly TextBox _name = new();
    private readonly ComboBox _kind = new() { DropDownStyle = ComboBoxStyle.DropDownList };

    private readonly Panel _sonyPanel = new();
    private readonly NumericUpDown _sonyCommand = new() { Minimum = 0, Maximum = 127, Width = 70 };
    private readonly NumericUpDown _sonyAddress = new() { Minimum = 0, Maximum = 31, Value = 1, Width = 70 };
    private readonly ComboBox _sonyBits = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 70 };
    private readonly NumericUpDown _sonyExtended = new() { Minimum = 0, Maximum = 255, Width = 70, Enabled = false };

    private readonly Panel _necPanel = new();
    private readonly NumericUpDown _necDevice = new() { Minimum = 0, Maximum = 255, Width = 70 };
    private readonly NumericUpDown _necSubdevice = new() { Minimum = 0, Maximum = 255, Width = 70 };
    private readonly NumericUpDown _necFunction = new() { Minimum = 0, Maximum = 255, Width = 70 };

    private readonly Panel _otherPanel = new();
    private readonly TextBox _otherProtocol = new() { Width = 200 };
    private readonly TextBox _otherParameters = new() { Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, Width = 370, Height = 60 };

    private readonly Label _preview = new() { AutoSize = false, Font = new Font("Consolas", 9.5f, FontStyle.Bold) };
    private readonly TextBox _notes = new();
    private readonly CheckBox _disabled = new() { Text = "Disabled by default (hidden until enabled in Home Assistant)", AutoSize = true };
    private readonly ComboBox _category = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };

    public AddButtonDialog()
    {
        Text = "Add a button by hand";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(540, 440);

        _kind.Items.AddRange(new object[]
        {
            "Sony (command + address)",
            "NEC (irdb numbers: device, subdevice, function)",
            "Other (protocol name + parameters)",
        });
        _kind.SelectedIndex = 0;
        _sonyBits.Items.AddRange(new object[] { "12", "15", "20" });
        _sonyBits.SelectedIndex = 0;
        _category.Items.AddRange(new object[] { "(none)", "Config", "Diagnostic" });
        _category.SelectedIndex = 0;

        Place(Caption("Name:"), 12, 15);
        Place(_name, 110, 12, 410);
        Place(Caption("Type:"), 12, 51);
        Place(_kind, 110, 48, 410);

        BuildSonyPanel();
        BuildNecPanel();
        BuildOtherPanel();

        Place(Caption("ESPHome code:"), 12, 232);
        Place(_preview, 110, 232, 410, 36);
        Place(Caption("Notes:"), 12, 282);
        Place(_notes, 110, 279, 410);
        Place(_disabled, 110, 316);
        Place(Caption("Category:"), 12, 350);
        Place(_category, 110, 347);

        var ok = new Button { Text = "Add", Location = new Point(352, 396), Size = new Size(80, 30) };
        var cancel = new Button
        {
            Text = "Cancel",
            Location = new Point(440, 396),
            Size = new Size(80, 30),
            DialogResult = DialogResult.Cancel,
        };
        ok.Click += (_, _) => Accept();
        Controls.Add(ok);
        Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;

        _kind.SelectedIndexChanged += (_, _) => KindChanged();
        _sonyBits.SelectedIndexChanged += (_, _) => BitsChanged();
        foreach (var numeric in new[] { _sonyCommand, _sonyAddress, _sonyExtended, _necDevice, _necSubdevice, _necFunction })
        {
            numeric.ValueChanged += (_, _) => UpdatePreview();
        }

        _otherProtocol.TextChanged += (_, _) => UpdatePreview();
        _otherParameters.TextChanged += (_, _) => UpdatePreview();

        KindChanged();
        Shown += (_, _) => _name.Focus();
    }

    public string ButtonName { get; private set; } = string.Empty;

    public DecodedFrame? Frame { get; private set; }

    public string? Notes { get; private set; }

    public bool DisabledByDefault { get; private set; }

    public string? Category { get; private set; }

    // ---- Layout helpers ----------------------------------------------------------------------

    private static Label Caption(string text) => new() { Text = text, AutoSize = true };

    private void Place(Control control, int x, int y, int width = 0, int height = 0)
    {
        control.Location = new Point(x, y);
        if (width > 0 && height > 0)
        {
            control.Size = new Size(width, height);
        }
        else if (width > 0)
        {
            control.Width = width;
        }

        Controls.Add(control);
    }

    private static void PlaceIn(Panel panel, Control control, int x, int y)
    {
        control.Location = new Point(x, y);
        panel.Controls.Add(control);
    }

    private void BuildSonyPanel()
    {
        _sonyPanel.Location = new Point(12, 84);
        _sonyPanel.Size = new Size(516, 136);
        PlaceIn(_sonyPanel, Caption("Command (0-127):"), 0, 6);
        PlaceIn(_sonyPanel, _sonyCommand, 130, 3);
        PlaceIn(_sonyPanel, Caption("Address:"), 240, 6);
        PlaceIn(_sonyPanel, _sonyAddress, 300, 3);
        PlaceIn(_sonyPanel, Caption("Bits:"), 0, 40);
        PlaceIn(_sonyPanel, _sonyBits, 130, 37);
        PlaceIn(_sonyPanel, Caption("Extended (20-bit only):"), 240, 40);
        PlaceIn(_sonyPanel, _sonyExtended, 400, 37);
        PlaceIn(_sonyPanel, new Label
        {
            Text = "A TV usually uses address 1. Hidden codes are command numbers, often found by stepping through them.",
            Size = new Size(500, 40),
        }, 0, 76);
        Controls.Add(_sonyPanel);
    }

    private void BuildNecPanel()
    {
        _necPanel.Location = new Point(12, 84);
        _necPanel.Size = new Size(516, 136);
        PlaceIn(_necPanel, Caption("Device:"), 0, 6);
        PlaceIn(_necPanel, _necDevice, 130, 3);
        PlaceIn(_necPanel, Caption("Subdevice:"), 240, 6);
        PlaceIn(_necPanel, _necSubdevice, 330, 3);
        PlaceIn(_necPanel, Caption("Function:"), 0, 40);
        PlaceIn(_necPanel, _necFunction, 130, 37);
        PlaceIn(_necPanel, new Label
        {
            Text = "The numbers used by the irdb database. For a plain NEC code the subdevice is 255 minus the device.",
            Size = new Size(500, 40),
        }, 0, 76);
        Controls.Add(_necPanel);
    }

    private void BuildOtherPanel()
    {
        _otherPanel.Location = new Point(12, 84);
        _otherPanel.Size = new Size(516, 136);
        PlaceIn(_otherPanel, Caption("Protocol:"), 0, 6);
        PlaceIn(_otherPanel, _otherProtocol, 130, 3);
        PlaceIn(_otherPanel, Caption("Parameters:"), 0, 40);
        PlaceIn(_otherPanel, _otherParameters, 130, 37);
        PlaceIn(_otherPanel, new Label
        {
            Text = "One per line, as ESPHome logs them: for example  data=0x4B36AA55  and  nbits=32.",
            Size = new Size(500, 20),
        }, 0, 106);
        Controls.Add(_otherPanel);
    }

    // ---- Behaviour ---------------------------------------------------------------------------

    private void KindChanged()
    {
        _sonyPanel.Visible = _kind.SelectedIndex == 0;
        _necPanel.Visible = _kind.SelectedIndex == 1;
        _otherPanel.Visible = _kind.SelectedIndex == 2;
        UpdatePreview();
    }

    private void BitsChanged()
    {
        var bits = int.Parse(_sonyBits.SelectedItem?.ToString() ?? "12", System.Globalization.CultureInfo.InvariantCulture);
        _sonyAddress.Maximum = bits == 15 ? 255 : 31;
        _sonyExtended.Enabled = bits == 20;
        UpdatePreview();
    }

    private bool TryBuildFrame(out DecodedFrame? frame, out string? error)
    {
        frame = null;
        error = null;

        try
        {
            switch (_kind.SelectedIndex)
            {
                case 0:
                    var bits = int.Parse(_sonyBits.SelectedItem?.ToString() ?? "12", System.Globalization.CultureInfo.InvariantCulture);
                    frame = ManualCodes.Sony((int)_sonyCommand.Value, (int)_sonyAddress.Value, bits, (int)_sonyExtended.Value);
                    return true;

                case 1:
                    frame = ManualCodes.NecFromIrdb((int)_necDevice.Value, (int)_necSubdevice.Value, (int)_necFunction.Value);
                    return true;

                default:
                    var parameters = new List<KeyValuePair<string, string>>();
                    foreach (var rawLine in _otherParameters.Lines)
                    {
                        var line = rawLine.Trim();
                        if (line.Length == 0)
                        {
                            continue;
                        }

                        var equals = line.IndexOf('=');
                        if (equals <= 0 || equals == line.Length - 1)
                        {
                            error = $"\"{line}\" is not key=value.";
                            return false;
                        }

                        parameters.Add(new KeyValuePair<string, string>(line[..equals].Trim(), line[(equals + 1)..].Trim()));
                    }

                    if (string.IsNullOrWhiteSpace(_otherProtocol.Text))
                    {
                        error = "Enter a protocol name.";
                        return false;
                    }

                    frame = ManualCodes.Generic(_otherProtocol.Text, parameters);
                    return true;
            }
        }
        catch (ArgumentException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private void UpdatePreview()
    {
        if (TryBuildFrame(out var frame, out var error) && frame is not null)
        {
            _preview.ForeColor = SystemColors.ControlText;
            _preview.Text = frame.Protocol + "   " + string.Join("   ", frame.Parameters.Select(p => p.Key + " " + p.Value));
        }
        else
        {
            _preview.ForeColor = Color.Firebrick;
            _preview.Text = error ?? string.Empty;
        }
    }

    private void Accept()
    {
        if (string.IsNullOrWhiteSpace(_name.Text))
        {
            MessageBox.Show(this, "Enter a name for the button.", "Add a button", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _name.Focus();
            return;
        }

        if (!TryBuildFrame(out var frame, out var error) || frame is null)
        {
            MessageBox.Show(this, error ?? "The code is not valid.", "Add a button", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ButtonName = _name.Text.Trim();
        Frame = frame;
        Notes = string.IsNullOrWhiteSpace(_notes.Text) ? null : _notes.Text.Trim();
        DisabledByDefault = _disabled.Checked;
        Category = _category.SelectedIndex switch
        {
            1 => EntityCategories.Config,
            2 => EntityCategories.Diagnostic,
            _ => null,
        };
        DialogResult = DialogResult.OK;
    }
}

namespace IrCapture.WinForms;

/// <summary>Asks for the name of a captured button. The name box is pre-filled when the code is already stored.</summary>
internal sealed class NamePromptDialog : Form
{
    private readonly TextBox _name = new();
    private readonly CheckBox _disabled = new() { Text = "Disabled by default (hidden until enabled in Home Assistant)", AutoSize = true };

    /// <param name="codeText">The captured code, already formatted for display.</param>
    /// <param name="disabledByDefault">The starting state of the "Disabled by default" box.</param>
    public NamePromptDialog(string codeText, string? suggestedName, int pressCount, bool disabledByDefault = false)
    {
        Text = "Name this button";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(460, 236);

        var info = new Label
        {
            Text = $"Captured after {pressCount} identical presses:{Environment.NewLine}{codeText}",
            Location = new Point(12, 12),
            Size = new Size(436, 64),
        };

        var prompt = new Label
        {
            Text = suggestedName is null
                ? "Button name:"
                : "This code already has a name. Keep it to redo the capture, or type a new name to rename it:",
            Location = new Point(12, 80),
            Size = new Size(436, 36),
        };

        _name.Location = new Point(12, 120);
        _name.Size = new Size(436, 27);
        _name.Text = suggestedName ?? string.Empty;
        _name.SelectAll();

        _disabled.Location = new Point(12, 154);
        _disabled.Checked = disabledByDefault;

        var ok = new Button { Text = "OK", Location = new Point(272, 192), Size = new Size(84, 30) };
        var cancel = new Button
        {
            Text = "Discard",
            Location = new Point(364, 192),
            Size = new Size(84, 30),
            DialogResult = DialogResult.Cancel,
        };

        ok.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_name.Text))
            {
                _name.Focus();
                return;
            }

            DialogResult = DialogResult.OK;
        };

        AcceptButton = ok;
        CancelButton = cancel;
        Controls.AddRange(new Control[] { info, prompt, _name, _disabled, ok, cancel });
        Shown += (_, _) => _name.Focus();
    }

    public string ButtonName => _name.Text.Trim();

    public bool DisabledByDefault => _disabled.Checked;
}

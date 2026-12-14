using System.Runtime.InteropServices;

namespace IrCapture.WinForms;

/// <summary>
/// The buttons table, with copy and paste that behave the way people expect.
/// While a cell is being edited, Ctrl+C, Ctrl+X and Ctrl+V work on the selected text in that cell.
/// Otherwise Ctrl+C copies the text of the current cell (never the whole row) and Ctrl+V hands the clipboard
/// text to <see cref="PasteTextRequested"/> (the form puts it in the Notes of the selected rows).
/// </summary>
internal sealed class ButtonGrid : DataGridView
{
    public ButtonGrid()
    {
        // The built-in copy puts the whole selected row on the clipboard, even while editing a cell.
        ClipboardCopyMode = DataGridViewClipboardCopyMode.Disable;
    }

    /// <summary>Raised for Ctrl+V when no cell is being edited. The argument is the clipboard text.</summary>
    public event Action<string>? PasteTextRequested;

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        var ctrlOnly = (keyData & Keys.Modifiers) == Keys.Control;

        if (ctrlOnly && key is Keys.C or Keys.V or Keys.X)
        {
            if (IsCurrentCellInEditMode)
            {
                if (EditingControl is TextBoxBase box)
                {
                    switch (key)
                    {
                        case Keys.C:
                            box.Copy();
                            break;
                        case Keys.X:
                            box.Cut();
                            break;
                        default:
                            box.Paste();
                            break;
                    }

                    return true;
                }

                return base.ProcessCmdKey(ref msg, keyData);   // a drop-down cell: leave it alone
            }

            switch (key)
            {
                case Keys.C:
                    CopyCurrentCell();
                    break;
                case Keys.V:
                    var text = ReadClipboardText();
                    if (text.Length > 0)
                    {
                        PasteTextRequested?.Invoke(text);
                    }

                    break;
            }

            return true;   // handled (Ctrl+X does nothing outside a cell edit); never the built-in row copy
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void CopyCurrentCell()
    {
        var text = CurrentCell?.FormattedValue?.ToString();
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        try
        {
            Clipboard.SetText(text);
        }
        catch (ExternalException)
        {
            // Another program has the clipboard locked; nothing useful to do.
        }
    }

    private static string ReadClipboardText()
    {
        try
        {
            return Clipboard.ContainsText() ? Clipboard.GetText() : string.Empty;
        }
        catch (ExternalException)
        {
            return string.Empty;
        }
    }
}

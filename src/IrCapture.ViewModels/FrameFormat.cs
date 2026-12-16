using IrCapture.Core.Model;
using IrCapture.Core.Parsing;

namespace IrCapture.ViewModels;

/// <summary>How a captured frame is shown in the window and in the name prompt.</summary>
public static class FrameFormat
{
    /// <summary>One line: the protocol and ESPHome's raw parameters. A Pronto code is shown as a short summary.</summary>
    public static string Line(DecodedFrame frame) =>
        IsPronto(frame)
            ? CodeDescriber.Describe(frame).Text   // the full timing is far too long for one line
            : frame.Protocol + "   " + string.Join("   ", frame.Parameters.Select(p => p.Key + " " + p.Value));

    /// <summary>The decoded numbers first, then ESPHome's raw values in brackets.</summary>
    public static string ForPrompt(DecodedFrame frame)
    {
        var description = CodeDescriber.Describe(frame);
        if (IsPronto(frame))
        {
            return description.Text;
        }

        return description.IsDecoded
            ? description.Text + Environment.NewLine + "(" + frame.Protocol + "   " + description.Raw + ")"
            : frame.Protocol + "   " + description.Raw;
    }

    private static bool IsPronto(DecodedFrame frame) =>
        frame.Protocol.Equals("Pronto", StringComparison.OrdinalIgnoreCase) && CodeDescriber.Describe(frame).IsDecoded;
}

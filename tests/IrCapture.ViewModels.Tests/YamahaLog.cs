namespace IrCapture.ViewModels.Tests;

/// <summary>
/// ESPHome's log for three presses of a Yamaha RAX33 remote (Line 1, Line 2, Line 3), as captured from a real board.
/// Every press makes the board print the same signal as JVC, LG, NEC, Pioneer and Pronto, then a short NEC repeat code.
/// </summary>
internal static class YamahaLog
{
    public static readonly string[] Line1 =
    {
        "[D][remote.beo4:085]: Beo4: n_sym=68",
        "[I][remote.jvc:048]: Received JVC: data=0x5EA1",
        "[I][remote.lg:053]: Received LG: data=0x5EA1837C, nbits=32",
        "[I][remote.nec:085]: Received NEC: address=0x857A, command=0x3EC1 command_repeats=1",
        "[I][remote.pioneer:148]: Received Pioneer: rc_code_X=0x5EC1",
        "[I][remote.pronto:231]: Received Pronto: data=",
        "[I][remote.pronto:239]: 0000 006D 0022 0000 015A 00AD 0015 0016 0015 0041 0015 0016 0015 0041 0015 0041 0015 0041 0015 0041 0015 0016 0015 0041 0015 0016 0015 0041 0015 0016 0015 0016 0015 0016 0015 0016 0015 0041 0015 0041 0015 0016 0015 0016 0015 0016 ",
        "[I][remote.pronto:239]: 0015 0016 0015 0016 0015 0041 0015 0041 0015 0016 0015 0041 0015 0041 0015 0041 0015 0041 0015 0041 0015 0016 0015 0016 0015 0181 ",
        "[I][remote.pronto:231]: Received Pronto: data=",
        "[I][remote.pronto:239]: 0000 006D 0002 0000 015A 0057 0015 0181 ",
    };

    public static readonly string[] Line2 =
    {
        "[D][remote.beo4:085]: Beo4: n_sym=68",
        "[I][remote.jvc:048]: Received JVC: data=0x5EA1",
        "[I][remote.lg:053]: Received LG: data=0x5EA19867, nbits=32",
        "[I][remote.nec:085]: Received NEC: address=0x857A, command=0xE619 command_repeats=1",
        "[I][remote.pioneer:148]: Received Pioneer: rc_code_X=0x5E19",
        "[I][remote.pronto:231]: Received Pronto: data=",
        "[I][remote.pronto:239]: 0000 006D 0022 0000 015A 00AD 0015 0016 0015 0041 0015 0015 0015 0041 0015 0041 0015 0041 0015 0041 0015 0015 0015 0041 0015 0016 0015 0041 0015 0016 0015 0016 0015 0016 0015 0016 0015 0041 0015 0041 0015 0016 0015 0016 0015 0041 ",
        "[I][remote.pronto:239]: 0015 0041 0015 0016 0015 0016 0015 0016 0015 0016 0015 0041 0015 0041 0015 0016 0015 0016 0015 0041 0015 0041 0015 0041 0015 0181 ",
        "[I][remote.pronto:231]: Received Pronto: data=",
        "[I][remote.pronto:239]: 0000 006D 0002 0000 015A 0057 0016 0181 ",
    };

    public static readonly string[] Line3 =
    {
        "[D][remote.beo4:085]: Beo4: n_sym=68",
        "[I][remote.jvc:048]: Received JVC: data=0x5EA1",
        "[I][remote.lg:053]: Received LG: data=0x5EA118E7, nbits=32",
        "[I][remote.nec:085]: Received NEC: address=0x857A, command=0xE718 command_repeats=1",
        "[I][remote.pioneer:148]: Received Pioneer: rc_code_X=0x5E18",
        "[I][remote.pronto:231]: Received Pronto: data=",
        "[I][remote.pronto:239]: 0000 006D 0022 0000 015A 00AD 0015 0016 0015 0041 0015 0016 0015 0041 0015 0041 0015 0041 0015 0041 0015 0016 0015 0041 0015 0016 0015 0041 0015 0016 0015 0016 0015 0015 0015 0016 0015 0041 0015 0016 0015 0016 0015 0016 0015 0041 ",
        "[I][remote.pronto:239]: 0015 0041 0015 0015 0015 0016 0015 0016 0015 0041 0015 0041 0015 0041 0015 0016 0015 0016 0015 0041 0015 0041 0015 0041 0015 0181 ",
        "[I][remote.pronto:231]: Received Pronto: data=",
        "[I][remote.pronto:239]: 0000 006D 0002 0000 015A 0057 0015 0181 ",
    };
}

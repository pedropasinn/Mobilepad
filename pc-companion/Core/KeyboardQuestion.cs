namespace Mobilepad.Companion;

/// <summary>
/// The question the windows show: may this phone press keys here? It stays about the same phone while that one
/// asks, and an answer counts only for the phone that was on screen, never for another that took its place.
/// Used from the window's thread.
/// </summary>
public sealed class KeyboardQuestion(CompanionServer server)
{
    /// <summary>A question that has just changed ignores clicks for this long: they were meant for the one before.</summary>
    public const int SettleMs = 700;

    private long _since;

    /// <summary>The phone to name in the window; null hides the question.</summary>
    public PhoneSession? Phone { get; private set; }

    /// <summary>Call when the sessions change, before drawing.</summary>
    public PhoneSession? Refresh(long now)
    {
        if (Phone is { } shown && server.IsAsking(shown)) return shown;
        var next = server.AskingForKeyboard;
        if (!ReferenceEquals(next, Phone)) _since = now;
        return Phone = next;
    }

    public bool Allow(long now) => Answer(now, server.AllowKeyboard);

    public bool Refuse(long now) => Answer(now, server.RefuseKeyboard);

    private bool Answer(long now, Func<PhoneSession, bool> answer) => Phone is { } phone && now - _since >= SettleMs && answer(phone);

    /// <summary>Who asks, by what the phone cannot choose: its place here and the address it came from.</summary>
    public static string Who(PhoneSession phone) => $"{phone.Slot + 1} · {phone.Remote.Address}";
}

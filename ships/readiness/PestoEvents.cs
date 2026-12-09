using System;

namespace NavalWargame.Ships.Readiness;

public enum PestoNoticeKind
{
    NewCasrep,
    PartsDelivered,
    CasrepClosed,
}

public readonly struct PestoNotice
{
    public readonly PestoNoticeKind Kind;
    public readonly Ship Ship;
    public readonly CasrepRecord Casrep;
    public readonly string Headline;
    public readonly string Detail;
    public readonly string Timestamp;

    public PestoNotice(PestoNoticeKind kind, Ship ship, CasrepRecord casrep, string headline, string detail, string timestamp)
    {
        Kind = kind;
        Ship = ship;
        Casrep = casrep;
        Headline = headline;
        Detail = detail;
        Timestamp = timestamp;
    }
}

/// <summary>
/// Lightweight theater event bus for non-intrusive PESTO &amp; CASREP notifications
/// (new casualties, parts deliveries, and completed ship's-force restorations).
/// </summary>
public static class PestoEvents
{
    public static event Action<PestoNotice> NoticeRaised;

    public static void Raise(PestoNotice notice) => NoticeRaised?.Invoke(notice);
}

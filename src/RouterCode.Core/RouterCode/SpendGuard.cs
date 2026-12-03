// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.Globalization;

namespace RouterCode;

/// <summary>
/// Spending limits. The session limit covers every tab of this RouterCode run; the daily limit is kept in
/// routercode.json so it survives restarts. Costs come from OpenRouter's usage report at the end of each reply,
/// so the check happens before every request: a single reply can still take you slightly past the limit.
/// </summary>
public static class SpendGuard
{
    private static double _session;
    private static bool _warnedSession, _warnedDay;

    public static double SessionSpent => _session;

    private static string Today => DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static double DaySpent(Config c) => c.SpendDate == Today ? c.SpentToday : 0;

    public static string Money(double value) => "$" + value.ToString("0.00##", CultureInfo.InvariantCulture);

    /// <summary>Why no new request may be sent, or null if spending is within the limits.</summary>
    public static string? Blocked(Config c)
    {
        if (c.SessionLimit > 0 && _session >= c.SessionLimit)
            return L.F("Spending limit reached: {0} of {1} in this session. Raise it in Settings or with /limit.",
                Money(_session), Money(c.SessionLimit));
        double day = DaySpent(c);
        if (c.DailyLimit > 0 && day >= c.DailyLimit)
            return L.F("Daily spending limit reached: {0} of {1} today. Raise it in Settings or with /limit.",
                Money(day), Money(c.DailyLimit));
        return null;
    }

    /// <summary>Adds a reply's cost. Returns a warning the first time 80 % of a limit is used, else null.</summary>
    public static string? Record(Config c, double cost, string? model = null)
    {
        if (cost <= 0) return null;
        c.AddUsage(model ?? c.Model, cost);
        _session += cost;
        if (c.SpendDate != Today)
        {
            c.SpendDate = Today;
            c.SpentToday = 0;
            _warnedDay = false;
        }
        c.SpentToday += cost;
        c.Save();

        string? warning = null;
        if (c.SessionLimit > 0 && !_warnedSession && _session >= 0.8 * c.SessionLimit)
        {
            _warnedSession = true;
            warning = L.F("Spending: {0} of your {1} session limit used.", Money(_session), Money(c.SessionLimit));
        }
        if (c.DailyLimit > 0 && !_warnedDay && c.SpentToday >= 0.8 * c.DailyLimit)
        {
            _warnedDay = true;
            string day = L.F("Spending: {0} of your {1} daily limit used today.", Money(c.SpentToday), Money(c.DailyLimit));
            warning = warning == null ? day : warning + " " + day;
        }
        return warning;
    }

    /// <summary>Lets the 80 % warnings show again after a limit is changed.</summary>
    public static void LimitsChanged()
    {
        _warnedSession = false;
        _warnedDay = false;
    }
}

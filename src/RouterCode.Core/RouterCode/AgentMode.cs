// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

namespace RouterCode;

/// <summary>
/// How much the agent may do without asking, per tab. Never saved: every new tab starts in Manual.
/// Whatever the mode, anything outside the project folder, inside .git, on a network path or in
/// RouterCode's own settings always asks.
/// </summary>
public enum AgentMode
{
    /// <summary>Ask before every file change and command.</summary>
    Manual,
    /// <summary>File changes inside the project are applied without asking; commands still ask.</summary>
    AcceptEdits,
    /// <summary>File changes and commands inside the project run without asking.</summary>
    Auto,
    /// <summary>Read-only: the agent investigates and writes a plan; edits and commands are blocked.</summary>
    Plan
}

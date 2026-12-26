using Godot;

namespace Dracokith.Debug;

/// <summary>
/// Headless CLI execution mode parsed from Godot process arguments before bootstrapping UI.
/// </summary>
public enum HeadlessCliMode
{
    None,
    SmokeTest,
    E2eProbe,
    Error
}

/// <summary>
/// Parsed headless command-line options for <c>--smoke-test[=&lt;suite&gt;]</c> and
/// <c>--e2e-probe=&lt;scenario&gt; --e2e-out=&lt;json_path&gt;</c>.
/// </summary>
public sealed record HeadlessCliOptions(
    HeadlessCliMode Mode,
    string SmokeSuite = "",
    string ProbeScenario = "",
    string ProbeOutPath = "",
    int ExitCode = 0,
    string ErrorMessage = "")
{
    public static readonly HashSet<string> ValidSmokeSuites = new(StringComparer.Ordinal)
    {
        "all",
        "sandbox",
        "combat-ux",
        "campaign"
    };

    public static readonly HashSet<string> ValidProbeScenarios = new(StringComparer.Ordinal)
    {
        "combat_stage0_solo",
        "combat_stage1_duo",
        "combat_stage2_trio_loom",
        "combat_stage3_reserve",
        "combat_full_6_sandbox",
        "campaign_full_arc",
        "sandbox_and_f1_jump"
    };

    public static HeadlessCliOptions ParseFromProcess()
    {
        string[] userArgs = OS.GetCmdlineUserArgs();
        string[] allArgs = OS.GetCmdlineArgs();
        return Parse(userArgs, allArgs);
    }

    public static HeadlessCliOptions Parse(string[] userArgs, string[] allArgs)
    {
        string[] source = ContainsRecognizedFlag(userArgs) ? userArgs : allArgs;
        if (!ContainsRecognizedFlag(source))
        {
            return new HeadlessCliOptions(HeadlessCliMode.None);
        }

        bool sawSmoke = false;
        string? smokeSuite = null;
        bool sawProbe = false;
        string? probeScenario = null;
        bool sawOut = false;
        string? probeOutPath = null;

        for (int i = 0; i < source.Length; i++)
        {
            string arg = source[i] ?? string.Empty;

            if (string.Equals(arg, "--smoke-test", StringComparison.OrdinalIgnoreCase))
            {
                if (sawSmoke)
                {
                    return Error("Duplicate --smoke-test flag is not allowed.");
                }

                sawSmoke = true;
                if (i + 1 < source.Length && !(source[i + 1] ?? string.Empty).StartsWith('-'))
                {
                    smokeSuite = (source[++i] ?? string.Empty).Trim();
                }
                else
                {
                    smokeSuite = "all";
                }

                continue;
            }

            if (arg.StartsWith("--smoke-test=", StringComparison.OrdinalIgnoreCase))
            {
                if (sawSmoke)
                {
                    return Error("Duplicate --smoke-test flag is not allowed.");
                }

                sawSmoke = true;
                smokeSuite = arg["--smoke-test=".Length..].Trim();
                continue;
            }

            if (string.Equals(arg, "--e2e-probe", StringComparison.OrdinalIgnoreCase))
            {
                if (sawProbe)
                {
                    return Error("Duplicate --e2e-probe flag is not allowed.");
                }

                sawProbe = true;
                if (i + 1 < source.Length && !(source[i + 1] ?? string.Empty).StartsWith('-'))
                {
                    probeScenario = (source[++i] ?? string.Empty).Trim();
                }
                else
                {
                    probeScenario = string.Empty;
                }

                continue;
            }

            if (arg.StartsWith("--e2e-probe=", StringComparison.OrdinalIgnoreCase))
            {
                if (sawProbe)
                {
                    return Error("Duplicate --e2e-probe flag is not allowed.");
                }

                sawProbe = true;
                probeScenario = arg["--e2e-probe=".Length..].Trim();
                continue;
            }

            if (string.Equals(arg, "--e2e-out", StringComparison.OrdinalIgnoreCase))
            {
                if (sawOut)
                {
                    return Error("Duplicate --e2e-out flag is not allowed.");
                }

                sawOut = true;
                if (i + 1 < source.Length && !(source[i + 1] ?? string.Empty).StartsWith('-'))
                {
                    probeOutPath = (source[++i] ?? string.Empty).Trim();
                }
                else
                {
                    probeOutPath = string.Empty;
                }

                continue;
            }

            if (arg.StartsWith("--e2e-out=", StringComparison.OrdinalIgnoreCase))
            {
                if (sawOut)
                {
                    return Error("Duplicate --e2e-out flag is not allowed.");
                }

                sawOut = true;
                probeOutPath = arg["--e2e-out=".Length..].Trim();
                continue;
            }
        }

        if (sawSmoke && (sawProbe || sawOut))
        {
            return Error("Conflicting flags: --smoke-test cannot be combined with --e2e-probe or --e2e-out.");
        }

        if (sawSmoke)
        {
            if (string.IsNullOrWhiteSpace(smokeSuite))
            {
                return Error("Empty --smoke-test suite value. Valid suites: all, sandbox, combat-ux, campaign.");
            }

            string normalizedSuite = smokeSuite.ToLowerInvariant();
            if (!ValidSmokeSuites.Contains(normalizedSuite))
            {
                return Error($"Unknown --smoke-test suite '{smokeSuite}'. Valid suites: all, sandbox, combat-ux, campaign.");
            }

            return new HeadlessCliOptions(HeadlessCliMode.SmokeTest, SmokeSuite: normalizedSuite);
        }

        if (sawOut && !sawProbe)
        {
            return Error("--e2e-out was specified without --e2e-probe=<scenario>.");
        }

        if (sawProbe)
        {
            if (string.IsNullOrWhiteSpace(probeScenario))
            {
                return Error(
                    "Missing or empty --e2e-probe scenario. Valid scenarios: " +
                    string.Join(", ", ValidProbeScenarios.OrderBy(s => s, StringComparer.Ordinal)) + ".");
            }

            if (!ValidProbeScenarios.Contains(probeScenario))
            {
                return Error(
                    $"Unknown --e2e-probe scenario '{probeScenario}'. Valid scenarios: " +
                    string.Join(", ", ValidProbeScenarios.OrderBy(s => s, StringComparer.Ordinal)) + ".");
            }

            if (!sawOut || string.IsNullOrWhiteSpace(probeOutPath))
            {
                return Error($"--e2e-probe={probeScenario} requires a non-empty --e2e-out=<json_path> argument.");
            }

            if (probeOutPath.EndsWith('/') || probeOutPath.EndsWith('\\') || System.IO.Directory.Exists(probeOutPath))
            {
                return Error($"--e2e-out path '{probeOutPath}' must be a file path, not a directory.");
            }

            return new HeadlessCliOptions(
                HeadlessCliMode.E2eProbe,
                ProbeScenario: probeScenario,
                ProbeOutPath: probeOutPath);
        }

        return new HeadlessCliOptions(HeadlessCliMode.None);
    }

    private static bool ContainsRecognizedFlag(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i] ?? string.Empty;
            if (string.Equals(arg, "--smoke-test", StringComparison.OrdinalIgnoreCase) ||
                arg.StartsWith("--smoke-test=", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(arg, "--e2e-probe", StringComparison.OrdinalIgnoreCase) ||
                arg.StartsWith("--e2e-probe=", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(arg, "--e2e-out", StringComparison.OrdinalIgnoreCase) ||
                arg.StartsWith("--e2e-out=", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static HeadlessCliOptions Error(string message) =>
        new(HeadlessCliMode.Error, ExitCode: 2, ErrorMessage: message);
}

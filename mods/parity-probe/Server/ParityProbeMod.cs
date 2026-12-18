using System.Collections.Concurrent;
using System.Text.Json;
using GameServer.Core;
using GameServer.Core.World;
using GameServer.Modding;

namespace LocalExile.Mods.ParityProbe;

/// <summary>
/// Keeps each player's latest final stats (the ones the server sends the client) and writes them on <c>/parity dump</c>.
/// <para>How: <see cref="GameEvents.FinalStatsBuilding"/> hands over the player's stat dictionary; the mod copies it, never
/// keeps the live one. A copy is made per player, dropped when the player leaves. Stat names come from the server's stat
/// catalog (<c>Program.Stats</c>), the same names as the client's Stats.dat table.</para>
/// </summary>
public sealed class ParityProbeMod : IMod
{
    sealed record Snapshot(string Character, int Level, string Class, Dictionary<uint, int> Stats);

    readonly ConcurrentDictionary<Player, Snapshot> _latest = new();
    string _folder = "";

    public void Load(IModContext mod)
    {
        string id = mod.Manifest.Id;
        _folder = mod.Folder;
        GameEvents.FinalStatsBuilding.Add(id, (player, stats) =>
        {
            // Copy now: the dictionary the server passes is its own, and it must not be changed or kept.
            var copy = new Dictionary<uint, int>(stats);
            _latest[player] = new Snapshot(Name(player), Level(player), ClassName(player), copy);
        });
        GameEvents.PlayerLeaving.Add(id, (player, why) =>
        {
            _latest.TryRemove(player, out _);
            return Task.CompletedTask;
        });
        GameEvents.Command(id, "parity",
            "/parity dump <path> (write your final stats as JSON; a relative path is under the mod's folder) | /parity status",
            Command, "dump", "status");
    }

    async Task Command(Player player, string[] args)
    {
        string word = args.Length > 0 ? args[0].ToLowerInvariant() : "";
        if (word == "status")
        {
            string text = _latest.TryGetValue(player, out var snapshot)
                ? $"Parity: stats captured for {snapshot.Character} ({snapshot.Stats.Count} stats)."
                : "Parity: no stats captured for you yet.";
            await player.Commands!.Reply(text);
            return;
        }
        if (word == "dump" && args.Length > 1)
        {
            string path = string.Join(' ', args.Skip(1));
            if (!_latest.TryGetValue(player, out var snapshot))
            {
                await player.Commands!.Reply("Parity: no stats captured for you yet.");
                return;
            }
            string full = ResolvePath(path);
            var stats = snapshot.Stats.OrderBy(s => s.Key)
                .Select(s => new StatLine(s.Key, Program.Stats.Name(s.Key), s.Value))
                .ToList();
            var document = new Dump(snapshot.Character, snapshot.Level, snapshot.Class, stats, Derived(snapshot.Stats));
            string json = JsonSerializer.Serialize(document, new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            await File.WriteAllTextAsync(full, json);
            await player.Commands!.Reply($"Parity: wrote {stats.Count} stats to {full}");
            return;
        }
        await player.Commands!.Reply("/parity dump <path> | /parity status");
    }

    /// <summary>Any player can type the command, so the file always goes under the mod's folder.</summary>
    string ResolvePath(string path)
    {
        if (Path.IsPathRooted(path)) throw new InvalidOperationException("the path must be relative to the mod's folder");
        string root = Path.GetFullPath(_folder);
        string full = Path.GetFullPath(Path.Combine(root, path));
        if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("the path must stay under the mod's folder");
        return full;
    }

    static string Name(Player player) => string.IsNullOrEmpty(player.Character.Name) ? "Exile" : player.Character.Name;

    static int Level(Player player) => Progression.LevelFor(player.Character.Experience, CharacterStats.LevelStarts);

    static string ClassName(Player player)
    {
        if (!ClientTables.Has("Characters")) return "";
        var table = ClientTables.Table("Characters");
        int row = player.Character.ClassRow;
        return row >= 0 && row < table.Count ? table[row].Text("Name") ?? "" : "";
    }

    sealed record StatLine(uint Id, string Name, int Value);

    sealed record Dump(string Character, int Level, string Class, List<StatLine> Stats, Dictionary<string, double> Derived);

    /// <summary>Numbers the server works out from the stats rather than sending as one (named after Path of Building's).</summary>
    static Dictionary<string, double> Derived(Dictionary<uint, int> stats)
    {
        int Get(uint id) => stats.GetValueOrDefault(id);
        uint maxMana = (uint)Math.Max(0, Get(Stat.MaximumMana));
        return new Dictionary<string, double>
        {
            ["ManaRegenRecovery"] = Math.Round(PanelStats.ManaPerMinute(Get, maxMana) / 60.0, 3),
        };
    }
}

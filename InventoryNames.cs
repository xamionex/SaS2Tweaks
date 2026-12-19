using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SaS2Tweaks;

/// The game saves every item as its position in the loot catalog, so removing an item renumbers the ones after it.
/// This keeps the item names next to those positions, and keeps items that are missing from the catalog until they return.
/// It has no game dependencies so it can be tested on its own.
internal static class InventoryNames
{
    /// Marks the save flags that carry the payload. The game ignores flags it does not know.
    public const string Prefix = "amione.inv1:";

    // Online flag sync copies each flag into a 1024 byte packet without checking its size, so the payload is split.
    private const int ChunkLength = 200;

    private const char Section = '\u001d';
    private const char Record = '\u001e';
    private const char Field = '\u001f';

    public sealed class Item
    {
        public int Index;
        public int Count;
        public int Upgrade;
        public bool Stockpiled;

        /// Empty when the position was outside the catalog at save time.
        public string Name = "";

        /// Equipment slots a missing item was in, so it can go back there.
        public List<int> Slots = new();
    }

    public sealed class Result
    {
        public List<Item> Items = new();
        public int[] Equipped;
        public List<Item> Missing = new();

        /// True when the save was last written without this mod after items changed, so positions were left alone.
        public bool Stale;
    }

    public static string Encode(IEnumerable<Item> present, IEnumerable<Item> missing)
    {
        var text = new StringBuilder();
        text.Append(string.Join(Record.ToString(), present.Select(i =>
            string.Join(Field.ToString(), Number(i.Index), i.Name, Number(i.Upgrade))).ToArray()));
        text.Append(Section);
        text.Append(string.Join(Record.ToString(), missing.Select(i =>
            string.Join(Field.ToString(), i.Name, Number(i.Count), Number(i.Upgrade), i.Stockpiled ? "1" : "0",
                string.Join(",", i.Slots.Select(Number).ToArray()))).ToArray()));
        return text.ToString();
    }

    public static bool IsChunk(string flag) => flag != null && flag.StartsWith(Prefix, StringComparison.Ordinal);

    /// Each chunk carries an id of the whole payload, so chunks synced over from another player are not mixed in.
    public static List<string> Split(string payload)
    {
        var id = payload.Aggregate(2166136261u, (hash, c) => unchecked((hash ^ c) * 16777619u)).ToString("x8");
        var chunks = new List<string>();
        for (var start = 0; start < payload.Length; start += ChunkLength)
            chunks.Add(Prefix + id + ":" + payload.Substring(start, Math.Min(ChunkLength, payload.Length - start)));
        return chunks;
    }

    /// Returns the payload of the first stored set of chunks, or null when there is none.
    public static string Join(IEnumerable<string> flags)
    {
        var chunks = flags.Where(IsChunk).ToList();
        if (chunks.Count == 0)
            return null;

        var head = chunks[0].Substring(0, chunks[0].IndexOf(':', Prefix.Length) + 1);
        return string.Concat(chunks.Where(c => c.StartsWith(head, StringComparison.Ordinal))
            .Select(c => c.Substring(head.Length)).ToArray());
    }

    /// Moves every loaded entry to where its name is now, takes out the missing ones and puts returned ones back.
    /// Indexes returned by <paramref name="indexOf"/> are negative for unknown names.
    public static Result Restore(IList<Item> loaded, int[] equipped, string payload, Func<string, int> indexOf)
    {
        var sections = payload.Split(Section);
        var saved = Records(sections[0])
            .Select(f => new Item { Index = Parse(f[0]), Name = f[1], Upgrade = Parse(f[2]) }).ToList();
        var missing = sections.Length < 2
            ? new List<Item>()
            : Records(sections[1]).Select(f => new Item
            {
                Name = f[0], Count = Parse(f[1]), Upgrade = Parse(f[2]), Stockpiled = f[3] == "1",
                Slots = f[4].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(Parse).ToList()
            }).ToList();

        var result = new Result { Equipped = (int[])equipped.Clone() };

        // Without the mod the game only appends items, so an unchanged start means the saved names still line up.
        var aligned = saved.Count <= loaded.Count && !saved.Where((s, i) => s.Index != loaded[i].Index).Any();
        result.Stale = !aligned;

        var moved = new int[loaded.Count];
        for (var i = 0; i < loaded.Count; i++)
        {
            var item = loaded[i];
            if (aligned && i < saved.Count && saved[i].Name.Length > 0)
            {
                item.Name = saved[i].Name;
                var index = indexOf(item.Name);
                // The stored rank only matters when the entry was read as a different item. Otherwise the loaded one is newer.
                if (index != item.Index)
                    item.Upgrade = saved[i].Upgrade;
                if (index < 0)
                {
                    item.Slots = Enumerable.Range(0, equipped.Length).Where(s => equipped[s] == i).ToList();
                    result.Missing.Add(item);
                    moved[i] = -1;
                    continue;
                }

                item.Index = index;
            }

            moved[i] = result.Items.Count;
            result.Items.Add(item);
        }

        for (var s = 0; s < result.Equipped.Length; s++)
            if (result.Equipped[s] >= 0 && result.Equipped[s] < moved.Length)
                result.Equipped[s] = moved[result.Equipped[s]];

        foreach (var item in missing)
        {
            var index = indexOf(item.Name);
            if (index < 0)
            {
                result.Missing.Add(item);
                continue;
            }

            item.Index = index;
            foreach (var slot in item.Slots)
                if (slot >= 0 && slot < result.Equipped.Length && result.Equipped[slot] == -1)
                    result.Equipped[slot] = result.Items.Count;
            result.Items.Add(item);
        }

        return result;
    }

    private static IEnumerable<string[]> Records(string section) =>
        section.Split(new[] { Record }, StringSplitOptions.RemoveEmptyEntries).Select(r => r.Split(Field));

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static int Parse(string value) => int.Parse(value, CultureInfo.InvariantCulture);
}

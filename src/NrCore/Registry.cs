using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NrCore
{
    public sealed class RegistryEntry
    {
        public int Slot { get; set; }
        public string Pack { get; set; }
    }

    /// <summary>
    /// Installation registry: GUID -> stable custom hero slot.
    /// Slots are never reused, so deleting a pack does not shift other heroes.
    /// </summary>
    public sealed class HeroRegistry
    {
        public int SchemaVersion { get; set; } = 1;
        public int NextSlot { get; set; } = HeroIds.FirstCustomSlot;
        public Dictionary<string, RegistryEntry> Heroes { get; set; } =
            new Dictionary<string, RegistryEntry>(StringComparer.OrdinalIgnoreCase);

        [JsonIgnore]
        public string Path { get; private set; }

        public static HeroRegistry Load(string path)
        {
            var full = System.IO.Path.GetFullPath(path);
            if (!File.Exists(full))
            {
                var empty = new HeroRegistry { Path = full };
                return empty;
            }

            var json = File.ReadAllText(full);
            var registry = JsonSerializer.Deserialize<HeroRegistry>(json, Options())
                ?? new HeroRegistry { Path = full };
            registry.Path = full;
            registry.Normalize();
            registry.Validate();
            return registry;
        }

        public int GetOrAssignSlot(string guid, string pack)
        {
            if (!System.Guid.TryParse(guid, out var parsed))
                throw new ArgumentException($"invalid GUID '{guid}'", nameof(guid));
            var key = parsed.ToString("D").ToLowerInvariant();

            if (Heroes.TryGetValue(key, out var existing))
            {
                existing.Pack = pack;
                return existing.Slot;
            }

            int slot = NextSlot;
            while (Heroes.Values.Any(e => e.Slot == slot)) slot++;
            Heroes[key] = new RegistryEntry { Slot = slot, Pack = pack };
            NextSlot = slot + 1;
            return slot;
        }

        public bool TryGetSlot(string guid, out int slot)
        {
            slot = 0;
            if (!System.Guid.TryParse(guid, out var parsed)) return false;
            if (Heroes.TryGetValue(parsed.ToString("D").ToLowerInvariant(), out var entry))
            {
                slot = entry.Slot;
                return true;
            }
            return false;
        }

        public void Save()
        {
            if (string.IsNullOrWhiteSpace(Path))
                throw new InvalidOperationException("registry path is not set");
            SaveAs(Path);
        }

        public void SaveAs(string path)
        {
            var full = System.IO.Path.GetFullPath(path);
            var parent = System.IO.Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

            Normalize();
            Validate();

            var json = JsonSerializer.Serialize(this, Options());
            var temp = full + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, full, true);
            Path = full;
        }

        public void Validate()
        {
            if (SchemaVersion != 1)
                throw new InvalidDataException($"registry.schemaVersion must be 1 (got {SchemaVersion})");
            if (NextSlot < HeroIds.FirstCustomSlot)
                throw new InvalidDataException($"registry.nextSlot must be >= {HeroIds.FirstCustomSlot}");

            var slots = new Dictionary<int, string>();
            foreach (var pair in Heroes)
            {
                if (!System.Guid.TryParse(pair.Key, out _))
                    throw new InvalidDataException($"registry contains invalid GUID '{pair.Key}'");
                if (pair.Value == null)
                    throw new InvalidDataException($"registry entry '{pair.Key}' is empty");
                if (pair.Value.Slot < HeroIds.FirstCustomSlot)
                    throw new InvalidDataException(
                        $"registry entry '{pair.Key}' has slot {pair.Value.Slot}; custom slots start at {HeroIds.FirstCustomSlot}");
                if (slots.TryGetValue(pair.Value.Slot, out var other))
                    throw new InvalidDataException(
                        $"registry conflict: GUIDs '{other}' and '{pair.Key}' both use slot {pair.Value.Slot}");
                slots[pair.Value.Slot] = pair.Key;
            }

            if (slots.Count > 0 && NextSlot <= slots.Keys.Max())
                throw new InvalidDataException(
                    $"registry.nextSlot ({NextSlot}) must be greater than the highest assigned slot ({slots.Keys.Max()})");
        }

        void Normalize()
        {
            SchemaVersion = 1;
            if (NextSlot < HeroIds.FirstCustomSlot) NextSlot = HeroIds.FirstCustomSlot;

            var normalized = new Dictionary<string, RegistryEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in Heroes ?? new Dictionary<string, RegistryEntry>())
            {
                if (!System.Guid.TryParse(pair.Key, out var guid)) continue;
                var key = guid.ToString("D").ToLowerInvariant();
                normalized[key] = pair.Value ?? new RegistryEntry();
            }
            Heroes = normalized;
        }

        static JsonSerializerOptions Options() => new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        };
    }
}

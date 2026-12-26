using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Westward.Contracts;

namespace Westward.Content
{
    public sealed class MemorySaveStorage : ISaveStorage
    {
        public string Raw { get; set; }
        public int Writes { get; private set; }
        public string Load() => Raw;
        public bool Save(string json)
        {
            Raw = json;
            Writes++;
            return true;
        }
    }

    public sealed class SaveSession
    {
        readonly RunSaveCatalog catalog;
        readonly Action<string> notify;
        ISaveStorage storage;
        string originalJson;

        public bool MemoryOnly { get; private set; }
        public string Warning { get; private set; }

        public SaveSession(ISaveStorage storage = null, Action<string> notify = null)
        {
            this.storage = storage;
            this.notify = notify;
            catalog = RunSaveCatalog.CreateEmpty();
            if (storage == null)
            {
                MemoryOnly = true;
                return;
            }

            try
            {
                originalJson = storage.Load();
                if (!string.IsNullOrWhiteSpace(originalJson))
                {
                    if (TryDeserialize(originalJson, out var loaded, out string reason) && loaded.Valid())
                        catalog = loaded;
                    else
                        Fallback(reason ?? "存档格式无效");
                }
            }
            catch
            {
                Fallback("无法读取本地存档");
            }
        }

        void Fallback(string reason)
        {
            storage = null;
            MemoryOnly = true;
            Warning = reason + "。本次进度仅保留在内存中，原存档不会被覆盖。";
            notify?.Invoke(Warning);
        }

        bool Persist()
        {
            if (storage == null || MemoryOnly) return true;
            try
            {
                string current = storage.Load();
                if (!string.Equals(current ?? "", originalJson ?? "", StringComparison.Ordinal))
                {
                    Fallback("本地存档已在其他页面更改");
                    return true;
                }
                string next = Serialize(catalog);
                if (!storage.Save(next))
                {
                    Fallback("无法写入本地存档");
                    return true;
                }
                originalJson = next;
            }
            catch
            {
                Fallback("无法写入本地存档");
            }
            return true;
        }

        public RunSaveCatalog Read() => catalog.Copy();

        public SaveSlotMeta[] ToMetaSlots()
        {
            var result = new SaveSlotMeta[RunSaveCatalog.TotalSlots];
            for (int i = 0; i < RunSaveCatalog.TotalSlots; i++)
                result[i] = catalog.slots[i].ToSummary();
            return result;
        }

        public bool HasContinue() => ContinueSlotId() >= 0;

        public int ContinueSlotId()
        {
            int bestId = -1;
            long bestTime = -1;
            for (int i = 0; i < RunSaveCatalog.TotalSlots; i++)
            {
                var s = catalog.slots[i];
                if (s == null || !s.occupied || !s.Valid()) continue;
                if (s.savedAtUnix > bestTime)
                {
                    bestTime = s.savedAtUnix;
                    bestId = i;
                }
            }
            return bestId;
        }

        public RunSaveSlot GetSlot(int slotId)
        {
            if (slotId < 0 || slotId >= RunSaveCatalog.TotalSlots) return null;
            return catalog.slots[slotId].Copy();
        }

        public bool TryLoadSlot(int slotId, out RunSaveSlot slot)
        {
            slot = null;
            if (slotId < 0 || slotId >= RunSaveCatalog.TotalSlots) return false;
            var candidate = catalog.slots[slotId];
            if (candidate == null || !candidate.occupied || !candidate.Valid()) return false;
            slot = candidate.Copy();
            return true;
        }

        public bool SaveAuto(RunSaveSlot slot, long savedAtUnix = 0) => SaveToSlot(RunSaveCatalog.AutoSlot, slot, savedAtUnix);

        public bool SaveManual(int slotId, RunSaveSlot slot, long savedAtUnix = 0)
        {
            if (slotId < 1 || slotId >= RunSaveCatalog.TotalSlots) return false;
            return SaveToSlot(slotId, slot, savedAtUnix);
        }

        bool SaveToSlot(int slotId, RunSaveSlot source, long savedAtUnix)
        {
            if (source == null || slotId < 0 || slotId >= RunSaveCatalog.TotalSlots) return false;
            var next = source.Copy();
            next.slotId = slotId;
            next.version = RunSaveCatalog.CurrentVersion;
            next.occupied = true;
            if (savedAtUnix > 0) next.savedAtUnix = savedAtUnix;
            if (!next.Valid()) return false;
            catalog.slots[slotId] = next;
            return Persist();
        }

        // An older manual checkpoint of this run must not pay a second time.
        public void RecordAwards(int seed, int mask)
        {
            bool changed = false;
            foreach (var slot in catalog.slots)
            {
                if (!slot.occupied || slot.seed != seed || (slot.awardMask & mask) == mask) continue;
                slot.awardMask |= mask;
                changed = true;
            }
            if (changed) Persist();
        }

        public bool ClearAutoSave() => DeleteSlot(RunSaveCatalog.AutoSlot);

        public bool DeleteSlot(int slotId)
        {
            if (slotId < 0 || slotId >= RunSaveCatalog.TotalSlots) return false;
            if (!catalog.slots[slotId].occupied) return false;
            catalog.slots[slotId] = new RunSaveSlot { slotId = slotId };
            return Persist();
        }

        public static string Serialize(RunSaveCatalog catalog)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            var sb = new StringBuilder(1024);
            sb.Append("{\"version\":").Append(catalog.version.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"slots\":[");
            for (int i = 0; i < catalog.slots.Length; i++)
            {
                if (i > 0) sb.Append(',');
                AppendSlot(sb, catalog.slots[i] ?? new RunSaveSlot { slotId = i });
            }
            sb.Append("]}");
            return sb.ToString();
        }

        static void AppendSlot(StringBuilder sb, RunSaveSlot s)
        {
            sb.Append("{\"slotId\":").Append(s.slotId.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"occupied\":").Append(s.occupied ? "true" : "false");
            sb.Append(",\"version\":").Append(s.version.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"savedAtUnix\":").Append(s.savedAtUnix.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"room\":").Append(s.room.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"tier\":").Append(s.tier.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"seed\":").Append(s.seed.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"weaponId\":").Append(s.weaponId.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"phase\":").Append(s.phase.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"hp\":").Append(s.hp.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"maxHp\":").Append(s.maxHp.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"ammo\":").Append(s.ammo.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"kills\":").Append(s.kills.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"counters\":").Append(s.counters.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"sealsEarned\":").Append(s.sealsEarned.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"elapsedTicks\":").Append(s.elapsedTicks.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"tutorialStep\":").Append(s.tutorialStep.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"awardMask\":").Append(s.awardMask.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"ranks\":"); AppendIntArray(sb, s.ranks);
            sb.Append(",\"relics\":"); AppendIntArray(sb, s.relics);
            sb.Append(",\"instantReload\":").Append(s.instantReload ? "true" : "false");
            sb.Append(",\"ward\":").Append(s.ward ? "true" : "false");
            sb.Append(",\"draftOffer\":"); AppendIntArray(sb, s.draftOffer);
            sb.Append(",\"overheatTicks\":").Append(s.overheatTicks.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"sharpStacks\":").Append(s.sharpStacks.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"windStepTicks\":").Append(s.windStepTicks.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"farSpreadCount\":").Append(s.farSpreadCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"farSpreadPenaltyTicks\":").Append(s.farSpreadPenaltyTicks.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"bladeMomentumTicks\":").Append(s.bladeMomentumTicks.ToString(CultureInfo.InvariantCulture));
            sb.Append('}');
        }

        static void AppendIntArray(StringBuilder sb, int[] arr)
        {
            sb.Append('[');
            if (arr != null)
            {
                for (int i = 0; i < arr.Length; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(arr[i].ToString(CultureInfo.InvariantCulture));
                }
            }
            sb.Append(']');
        }

        public static bool TryDeserialize(string json, out RunSaveCatalog catalog, out string error)
        {
            catalog = null;
            error = "存档格式无效";
            if (string.IsNullOrWhiteSpace(json)) return false;

            var reader = new JsonReader(json);
            if (!reader.TryReadCatalog(out var parsed)) return false;
            if (parsed.version > RunSaveCatalog.CurrentVersion)
            {
                error = "存档版本较新";
                return false;
            }
            if (!parsed.Valid()) return false;
            catalog = parsed;
            error = null;
            return true;
        }

        struct JsonReader
        {
            readonly string text;
            int pos;

            public JsonReader(string text) { this.text = text; pos = 0; }

            void SkipWs()
            {
                while (pos < text.Length && char.IsWhiteSpace(text[pos])) pos++;
            }

            bool Eat(char c)
            {
                SkipWs();
                if (pos < text.Length && text[pos] == c) { pos++; return true; }
                return false;
            }

            bool TryReadString(out string value)
            {
                value = null;
                if (!Eat('"')) return false;
                var sb = new StringBuilder();
                while (pos < text.Length)
                {
                    char c = text[pos++];
                    if (c == '"') { value = sb.ToString(); return true; }
                    if (c == '\\')
                    {
                        if (pos >= text.Length) return false;
                        char esc = text[pos++];
                        switch (esc)
                        {
                            case '"': case '\\': case '/': sb.Append(esc); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'u':
                                if (pos + 4 > text.Length) return false;
                                if (!int.TryParse(text.Substring(pos, 4), NumberStyles.HexNumber,
                                        CultureInfo.InvariantCulture, out int code)) return false;
                                sb.Append((char)code);
                                pos += 4;
                                break;
                            default: return false;
                        }
                    }
                    else if (c < 0x20) return false;
                    else sb.Append(c);
                }
                return false;
            }

            bool TryReadLong(out long value)
            {
                value = 0;
                SkipWs();
                int start = pos;
                if (pos < text.Length && text[pos] == '-') pos++;
                int digits = 0;
                while (pos < text.Length && text[pos] >= '0' && text[pos] <= '9') { pos++; digits++; }
                if (digits == 0) return false;
                if (pos < text.Length && (text[pos] == '.' || text[pos] == 'e' || text[pos] == 'E')) return false;
                return long.TryParse(text.Substring(start, pos - start), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out value);
            }

            bool TryReadInt(out int value)
            {
                value = 0;
                if (!TryReadLong(out long raw) || raw < int.MinValue || raw > int.MaxValue) return false;
                value = (int)raw;
                return true;
            }

            bool TryReadBool(out bool value)
            {
                value = false;
                SkipWs();
                if (pos + 4 <= text.Length && string.CompareOrdinal(text, pos, "true", 0, 4) == 0)
                {
                    pos += 4; value = true; return true;
                }
                if (pos + 5 <= text.Length && string.CompareOrdinal(text, pos, "false", 0, 5) == 0)
                {
                    pos += 5; value = false; return true;
                }
                return false;
            }

            bool TryReadIntArray(out int[] arr)
            {
                arr = null;
                if (!Eat('[')) return false;
                var list = new List<int>();
                if (Eat(']')) { arr = Array.Empty<int>(); return true; }
                while (true)
                {
                    if (!TryReadInt(out int v)) return false;
                    list.Add(v);
                    if (Eat(']')) { arr = list.ToArray(); return true; }
                    if (!Eat(',')) return false;
                }
            }

            bool SkipValue()
            {
                SkipWs();
                if (pos >= text.Length) return false;
                char c = text[pos];
                if (c == '"') return TryReadString(out _);
                if (c == '{')
                {
                    pos++;
                    if (Eat('}')) return true;
                    while (true)
                    {
                        if (!TryReadString(out _) || !Eat(':') || !SkipValue()) return false;
                        if (Eat('}')) return true;
                        if (!Eat(',')) return false;
                    }
                }
                if (c == '[')
                {
                    pos++;
                    if (Eat(']')) return true;
                    while (true)
                    {
                        if (!SkipValue()) return false;
                        if (Eat(']')) return true;
                        if (!Eat(',')) return false;
                    }
                }
                if (c == 't' || c == 'f') return TryReadBool(out _);
                if (pos + 4 <= text.Length && string.CompareOrdinal(text, pos, "null", 0, 4) == 0)
                {
                    pos += 4; return true;
                }
                int start = pos;
                if (text[pos] == '-') pos++;
                int digits = 0;
                while (pos < text.Length && text[pos] >= '0' && text[pos] <= '9') { pos++; digits++; }
                if (digits == 0) return false;
                if (pos < text.Length && text[pos] == '.')
                {
                    pos++;
                    int frac = 0;
                    while (pos < text.Length && text[pos] >= '0' && text[pos] <= '9') { pos++; frac++; }
                    if (frac == 0) return false;
                }
                if (pos < text.Length && (text[pos] == 'e' || text[pos] == 'E'))
                {
                    pos++;
                    if (pos < text.Length && (text[pos] == '+' || text[pos] == '-')) pos++;
                    int exp = 0;
                    while (pos < text.Length && text[pos] >= '0' && text[pos] <= '9') { pos++; exp++; }
                    if (exp == 0) return false;
                }
                return pos > start;
            }

            public bool TryReadCatalog(out RunSaveCatalog catalog)
            {
                catalog = null;
                if (!Eat('{')) return false;
                var result = new RunSaveCatalog { version = 0, slots = null };
                bool hasVersion = false, hasSlots = false;
                if (!Eat('}'))
                {
                    while (true)
                    {
                        if (!TryReadString(out string key) || !Eat(':')) return false;
                        if (key == "version")
                        {
                            if (!TryReadInt(out result.version)) return false;
                            hasVersion = true;
                        }
                        else if (key == "slots")
                        {
                            if (!TryReadSlots(out result.slots)) return false;
                            hasSlots = true;
                        }
                        else if (!SkipValue()) return false;

                        if (Eat('}')) break;
                        if (!Eat(',')) return false;
                    }
                }
                SkipWs();
                if (pos != text.Length || !hasVersion || !hasSlots) return false;
                catalog = result;
                return true;
            }

            bool TryReadSlots(out RunSaveSlot[] slots)
            {
                slots = null;
                if (!Eat('[')) return false;
                var list = new List<RunSaveSlot>(RunSaveCatalog.TotalSlots);
                if (Eat(']')) { slots = Array.Empty<RunSaveSlot>(); return true; }
                while (true)
                {
                    if (!TryReadSlot(out var slot)) return false;
                    list.Add(slot);
                    if (Eat(']')) { slots = list.ToArray(); return true; }
                    if (!Eat(',')) return false;
                }
            }

            bool TryReadSlot(out RunSaveSlot slot)
            {
                slot = null;
                if (!Eat('{')) return false;
                var s = new RunSaveSlot();
                if (!Eat('}'))
                {
                    while (true)
                    {
                        if (!TryReadString(out string key) || !Eat(':')) return false;
                        bool ok = key switch {
                            "slotId" => TryReadInt(out s.slotId),
                            "occupied" => TryReadBool(out s.occupied),
                            "version" => TryReadInt(out s.version),
                            "savedAtUnix" => TryReadLong(out s.savedAtUnix),
                            "room" => TryReadInt(out s.room),
                            "tier" => TryReadInt(out s.tier),
                            "seed" => TryReadInt(out s.seed),
                            "weaponId" => TryReadInt(out s.weaponId),
                            "phase" => TryReadInt(out s.phase),
                            "hp" => TryReadInt(out s.hp),
                            "maxHp" => TryReadInt(out s.maxHp),
                            "ammo" => TryReadInt(out s.ammo),
                            "kills" => TryReadInt(out s.kills),
                            "counters" => TryReadInt(out s.counters),
                            "sealsEarned" => TryReadInt(out s.sealsEarned),
                            "elapsedTicks" => TryReadInt(out s.elapsedTicks),
                            "tutorialStep" => TryReadInt(out s.tutorialStep),
                            "awardMask" => TryReadInt(out s.awardMask),
                            "ranks" => TryReadIntArray(out s.ranks),
                            "relics" => TryReadIntArray(out s.relics),
                            "instantReload" => TryReadBool(out s.instantReload),
                            "ward" => TryReadBool(out s.ward),
                            "draftOffer" => TryReadIntArray(out s.draftOffer),
                            "overheatTicks" => TryReadInt(out s.overheatTicks),
                            "sharpStacks" => TryReadInt(out s.sharpStacks),
                            "windStepTicks" => TryReadInt(out s.windStepTicks),
                            "farSpreadCount" => TryReadInt(out s.farSpreadCount),
                            "farSpreadPenaltyTicks" => TryReadInt(out s.farSpreadPenaltyTicks),
                            "bladeMomentumTicks" => TryReadInt(out s.bladeMomentumTicks),
                            _ => SkipValue()
                        };
                        if (!ok) return false;
                        if (Eat('}')) break;
                        if (!Eat(',')) return false;
                    }
                }
                slot = s;
                return true;
            }
        }
    }
}

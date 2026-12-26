using System;
using System.Collections.Generic;
using System.Linq;
using Westward.Contracts;

namespace Westward.Content
{
    public sealed class RulesCompiler : IRulesCompiler
    {
        readonly bool requireCampaign;

        // Only the two-room v0 test book may omit the boss and the supply pool.
        public RulesCompiler(bool requireCampaign = true)
        {
            this.requireCampaign = requireCampaign;
        }

        public ValidationReport Validate(GameRules rules)
        {
            var check = new Checks();
            if (rules == null)
                check.Require(false, "GameRules missing");
            else
                check.Run(rules, !requireCampaign && rules.Rooms?.Rooms?.Length == 2);
            return new ValidationReport { Ok = check.Errors.Count == 0, Errors = check.Errors.ToArray() };
        }

        public CompiledRules Compile(GameRules rules)
        {
            var report = Validate(rules);
            if (!report.Ok) throw new ArgumentException(string.Join("\n", report.Errors), nameof(rules));
            return new CompiledRules(Copy(rules));
        }

        sealed class Checks
        {
            internal readonly List<string> Errors = new List<string>();

            internal void Require(bool ok, string error)
            {
                if (!ok) Errors.Add(error);
            }

            void Range(int value, int min, int max, string path)
            {
                if (value < min || value > max) Errors.Add($"{path}={value} outside {min}..{max}");
            }

            void Ticks(int value, string path) => Range(value, 1, 3600, path);

            T[] List<T>(T[] items, string path, bool allowEmpty = false)
            {
                Require(items != null && (allowEmpty || items.Length > 0), path + " missing or empty");
                return items ?? Array.Empty<T>();
            }

            void Id(HashSet<int> seen, int id, string path)
            {
                if (id <= 0) Errors.Add($"{path} missing positive ID ({id})");
                else Require(seen.Add(id), $"{path} duplicate ID {id}");
            }

            Dictionary<int, T> Rows<T>(T[] rows, Func<T, int> key, string path) where T : class
            {
                var result = new Dictionary<int, T>();
                var seen = new HashSet<int>();
                int i = 0;
                foreach (var row in List(rows, path))
                {
                    string item = $"{path}[{i++}]";
                    if (row == null) { Errors.Add(item + " missing"); continue; }
                    int id = key(row);
                    Id(seen, id, item + ".Id");
                    if (id > 0) result[id] = row;
                }
                return result;
            }

            HashSet<int> Unique(int[] ids, string path, bool allowEmpty = false)
            {
                var seen = new HashSet<int>();
                foreach (int id in List(ids, path, allowEmpty)) Id(seen, id, path);
                return seen;
            }

            internal void Run(GameRules rules, bool fixture)
            {
                bool v3 = rules.Revision == GameEntry.Round2Revision;
                bool v4 = rules.Revision == GameEntry.Round3Revision;
                bool hasRound2 = v3 || v4;
                Require(fixture ? rules.Revision == GameEntry.FixtureRevision :
                    rules.Revision == GameEntry.CampaignRevision || hasRound2, "Revision invalid");
                Require(hasRound2 == (rules is GameRulesV3), "Revision / Round2 type mismatch");
                Require(v4 == (rules is GameRulesV4), "Revision / Round3 type mismatch");
                var start = rules.Start;
                Range(start.MaxHp, 1, 130, "Start.MaxHp");
                Range(start.Damage, 1, 16, "Start.Damage");
                Range(start.WalkSpeed, 1, 141, "Start.WalkSpeed");
                Range(start.DepthSpeed, 1, 66, "Start.DepthSpeed");
                Ticks(start.RollCooldownTicks, "Start.RollCooldownTicks");
                Timing(start.FireIntervalTicks, start.ManualReloadTicks, start.EmptyReloadTicks, "Start");
                var weapons = Rows(rules.Weapons, w => w.Id, "Weapons");
                Require(weapons.ContainsKey(1), "Weapons missing default ID 1");
                if (v4)
                {
                    Require(weapons.Count == 3 && weapons.ContainsKey(CampaignRules.ShortGun) &&
                        weapons.ContainsKey(CampaignRules.HeavyBladeGun), "Weapons missing V4 roster 1,2,3");
                    foreach (var w in weapons.Values)
                    {
                        string p = $"Weapons[{w.Id}]";
                        Range(w.Damage, 1, 24, p + ".Damage");
                        Range(w.FarDamage, 1, 24, p + ".FarDamage");
                        Range(w.NearX, 0, 640, p + ".NearX");
                        Range(w.FarX, w.NearX, 640, p + ".FarX");
                        Range(w.FireIntervalTicks, 10, 40, p + ".FireIntervalTicks");
                        Range(w.ManualReloadTicks, 30, 120, p + ".ManualReloadTicks");
                        Range(w.EmptyReloadTicks, 45, 150, p + ".EmptyReloadTicks");
                        Require(w.ManualReloadTicks <= w.EmptyReloadTicks, p + ".ManualReloadTicks exceeds EmptyReloadTicks");
                    }
                    Round3Weapons((rules as GameRulesV4)?.Round3, weapons, start);
                }
                else
                {
                    Require(fixture || (weapons.Count == 2 && weapons.ContainsKey(CampaignRules.ShortGun)),
                        "Weapons missing short gun ID 2");
                    foreach (var w in weapons.Values)
                    {
                        string p = $"Weapons[{w.Id}]";
                        Range(w.Damage, 1, 19, p + ".Damage");
                        Range(w.FarDamage, 1, 19, p + ".FarDamage");
                        Range(w.NearX, 0, 640, p + ".NearX");
                        Range(w.FarX, w.NearX, 640, p + ".FarX");
                        Timing(w.FireIntervalTicks, w.ManualReloadTicks, w.EmptyReloadTicks, p);
                        Require(w.FireIntervalTicks == start.FireIntervalTicks && w.ManualReloadTicks == start.ManualReloadTicks &&
                            w.EmptyReloadTicks == start.EmptyReloadTicks, p + " timing must match Start");
                        bool shortGun = w.Id == CampaignRules.ShortGun;
                        Require(w.NearX == (shortGun ? 100 : 0) && w.FarX == 640, p + ".NearX/FarX invalid");
                        Require(w.Damage == start.Damage + (shortGun ? 3 : 0) &&
                            w.FarDamage == start.Damage - (shortGun ? 2 : 0), p + ".Damage/FarDamage invalid");
                    }
                }
                Require(rules.TierRecoveryPct?.Length == 3, "TierRecoveryPct requires 3 tiers");
                foreach (int pct in List(rules.TierRecoveryPct, "TierRecoveryPct"))
                    Range(pct, 1, 100, "TierRecoveryPct");
                Require(rules.Heal.NormalPct == 40, "Heal.NormalPct must be 40");
                Require(rules.Heal.ElevatedPct == 60, "Heal.ElevatedPct must be 60");
                Require(Unique(rules.Heal.ElevatedRoomIds, "Heal.ElevatedRoomIds").SetEquals(new[] { 5, 9, 12 }),
                    "Heal.ElevatedRoomIds requires 5,9,12");

                var enemies = Enemies(rules.Enemies, fixture, hasRound2);
                Rooms(rules.Rooms, enemies, fixture);
                Cards(rules.Rewards, start, fixture);
                if (hasRound2 && Errors.Count == 0) Round2Validation.Check((GameRulesV3)rules, Errors);
            }

            void Round3Weapons(Round3Book book, Dictionary<int, WeaponDef> weapons, StatBlock start)
            {
                if (book == null) { Errors.Add("Round3 missing"); return; }
                var specs = Rows(book.Weapons, s => s.WeaponId, "Round3.Weapons");
                Require(specs.Count == weapons.Count && weapons.Keys.All(specs.ContainsKey),
                    "Round3.Weapons must match Weapons");
                foreach (var s in specs.Values)
                {
                    if (!weapons.TryGetValue(s.WeaponId, out var w)) continue;
                    string p = $"Round3.Weapons[{s.WeaponId}]";
                    Range(s.Capacity, 3, 8, p + ".Capacity");
                    Range(s.MeleeDamage, 6, 24, p + ".MeleeDamage");
                    Range(s.MeleeRange, 32, 64, p + ".MeleeRange");
                    Range(s.MeleeIntervalTicks, 8, 40, p + ".MeleeIntervalTicks");
                    Range(s.MoveSpeedPct, 60, 130, p + ".MoveSpeedPct");
                    Range(s.SlideCooldownDelta, -30, 30, p + ".SlideCooldownDelta");
                    Range(s.OverheatThreshold, 0, 10, p + ".OverheatThreshold");
                    Range(s.BuffDurationTicks, 0, 600, p + ".BuffDurationTicks");
                    Range(s.DebuffDurationTicks, 0, 600, p + ".DebuffDurationTicks");
                    Require(Enum.IsDefined(typeof(StatusKind), s.BuffKind), p + ".BuffKind invalid");
                    Require(Enum.IsDefined(typeof(StatusKind), s.DebuffKind), p + ".DebuffKind invalid");
                    Require(s.BuffKind == StatusKind.None || StatusBits.IsBuff(s.BuffKind) ||
                        s.BuffKind == StatusKind.ArmorBreak || s.BuffKind == StatusKind.Bleed,
                        p + ".BuffKind must be a positive effect");
                    Require(s.DebuffKind == StatusKind.None ||
                        (StatusBits.IsDebuff(s.DebuffKind) && s.DebuffKind != StatusKind.ArmorBreak &&
                         s.DebuffKind != StatusKind.Bleed), p + ".DebuffKind must be a player penalty");
                    Require(s.BuffKind == StatusKind.None ? s.BuffDurationTicks == 0 : s.BuffDurationTicks > 0,
                        p + ".BuffDurationTicks mismatch");
                    Require(s.DebuffKind == StatusKind.None ? s.DebuffDurationTicks == 0 : s.DebuffDurationTicks > 0,
                        p + ".DebuffDurationTicks mismatch");

                    double power = w.Damage * (double)start.FireIntervalTicks / w.FireIntervalTicks +
                                   s.MeleeDamage * 16.0 / s.MeleeIntervalTicks +
                                   (s.BuffKind == StatusKind.ArmorBreak ? 4.0 : 0.0);
                    if (power > start.Damage + 12.01)
                    {
                        bool hasCompensatingDebuff = s.DebuffKind != StatusKind.None &&
                            (s.Capacity < 5 || s.MoveSpeedPct < 100 || s.OverheatThreshold > 0 || w.FarDamage < start.Damage);
                        Require(hasCompensatingDebuff, p + " exceeds baseline power without compensating debuff");
                    }
                }
            }

            void Timing(int fire, int manual, int empty, string path)
            {
                Ticks(fire, path + ".FireIntervalTicks");
                Ticks(manual, path + ".ManualReloadTicks");
                Ticks(empty, path + ".EmptyReloadTicks");
                Require(manual <= empty, path + ".ManualReloadTicks exceeds EmptyReloadTicks");
            }

            Dictionary<int, EnemyDef> Enemies(EnemyBook book, bool fixture, bool v3)
            {
                var enemies = Rows(book?.Enemies, e => e.Id, "Enemies.Enemies");
                var attackIds = new HashSet<int>();
                var kinds = new HashSet<EnemyKind>();
                foreach (var e in enemies.Values)
                {
                    string p = $"Enemies[{e.Id}]";
                    Require(Enum.IsDefined(typeof(EnemyKind), e.Kind) && kinds.Add(e.Kind), p + ".Kind invalid or repeated");
                    Require(e.Id == (int)e.Kind, p + ".Id must match Kind");
                    Require(e.Attacks?.Length == (e.Kind == EnemyKind.Boss ? 5 : 1), p + ".Attacks incomplete");
                    Range(e.Hp, 1, 100000, p + ".Hp");
                    Range(e.Speed, 1, 640, p + ".Speed");
                    Range(e.PreferRange, 0, 640, p + ".PreferRange");
                    Range(e.BlockedWoodTicks, e.Kind == EnemyKind.Axe || e.Kind == EnemyKind.Shield ? 1 : 0,
                        3600, p + ".BlockedWoodTicks");
                    foreach (var a in List(e.Attacks, p + ".Attacks"))
                    {
                        if (a == null) { Errors.Add(p + ".Attacks missing row"); continue; }
                        string q = $"{p}.Attacks[{a.Id}]";
                        Id(attackIds, a.Id, q + ".Id");
                        Require(Enum.IsDefined(typeof(ShapeKind), a.Shape), q + ".Shape invalid");
                        Ticks(a.LockTicks, q + ".LockTicks");
                        bool bossAttack = e.Kind == EnemyKind.Boss;
                        int attackId = e.Kind switch {
                            EnemyKind.Gunner => 1, EnemyKind.Axe => 2, EnemyKind.Shield => 3,
                            EnemyKind.Charger when v3 => 100, EnemyKind.Thrower when v3 => 101, _ => 0
                        };
                        Require(bossAttack ? a.Id >= 4 && a.Id <= 8 : attackId > 0 && a.Id == attackId,
                            q + ".Id invalid for enemy");
                        ShapeKind expected = a.Id switch
                        {
                            2 => ShapeKind.AxeWedge, 3 => ShapeKind.ShieldBash, 5 => ShapeKind.FallingColumn,
                            6 => ShapeKind.Bayonet, 100 => ShapeKind.LowCharge, 101 => ShapeKind.Lob,
                            _ => ShapeKind.GunLine
                        };
                        Require(a.Shape == expected, q + ".Shape incompatible with attack");
                        if (bossAttack && a.Id == 7) Require(a.RecoveryTicks == 0, q + ".RecoveryTicks must chain");
                        else Ticks(a.RecoveryTicks, q + ".RecoveryTicks");
                        Range(a.Damage, 1, 100000, q + ".Damage");
                        Range(a.A, 1, 640, q + ".A");
                        Range(a.B, 0, 640, q + ".B");
                    }
                }
                Require(kinds.Contains(EnemyKind.Gunner) && kinds.Contains(EnemyKind.Axe), "Enemies missing opening kinds");
                var boss = book?.Boss;
                if (fixture)
                {
                    Require(boss == null && enemies.Count == 2, "Fixture requires two enemies and no Boss");
                    return enemies;
                }
                Require(kinds.Contains(EnemyKind.Shield), "Enemies missing Shield kind");
                if (boss == null) { Errors.Add("Enemies.Boss missing"); return enemies; }
                enemies.TryGetValue(boss.Id, out var actor);
                Require(actor?.Kind == EnemyKind.Boss, "Boss.Id must reference the boss enemy");
                Require(boss.Hp > 1 && boss.Hp == actor?.Hp, "Boss.Hp must match enemy Hp");
                Require(boss.PhaseHp > 0 && boss.PhaseHp == boss.Hp / 2, "Boss.PhaseHp must be half Hp");
                Ticks(boss.RestTicks, "Boss.RestTicks");
                Require(boss.AboveHalf?.SequenceEqual(new[] { 4, 5, 6 }) == true, "Boss.AboveHalf invalid sequence");
                Require(boss.BelowHalf?.SequenceEqual(new[] { 7, 8, 6, 5, 4 }) == true, "Boss.BelowHalf invalid sequence");
                foreach (var pair in new[] { (boss.AboveHalf, "Boss.AboveHalf"), (boss.BelowHalf, "Boss.BelowHalf") })
                    foreach (int id in List(pair.Item1, pair.Item2))
                        Require(actor?.Attacks?.Any(a => a?.Id == id) == true, $"{pair.Item2} unknown attack {id}");
                return enemies;
            }

            void Rooms(RoomBook book, Dictionary<int, EnemyDef> enemies, bool fixture)
            {
                var chunks = Rows(book?.Chunks, c => c.Id, "Rooms.Chunks");
                foreach (var c in chunks.Values)
                {
                    string p = $"Chunks[{c.Id}]";
                    Range(c.Socket, 1, 3, p + ".Socket");
                    foreach (int id in Unique(c.PropIds, p + ".PropIds", true))
                        Require(RoomPlanner.IsProp(id), $"{p}.PropIds unknown {id}");
                    Unique(c.SpawnSlotIds, p + ".SpawnSlotIds", c.Socket == 2);
                    Require(c.PropIds?.Length <= 1, p + ".PropIds exceeds one prop");
                    Require(c.SpawnSlotIds?.Length <= 2, p + ".SpawnSlotIds exceeds two slots");
                }

                var rooms = Rows(book?.Rooms, r => r.Id, "Rooms.Rooms");
                int count = fixture ? 2 : 12;
                Require(rooms.Count == count, $"Rooms requires {count} rooms");
                for (int id = 1; id <= count; id++)
                {
                    if (!rooms.TryGetValue(id, out var r)) { Errors.Add($"Rooms missing ID {id}"); continue; }
                    string p = $"Rooms[{id}]";
                    Require(r.District == 1 + (id - 1) / 4, p + ".District out of sequence");
                    Require(r.TemplateId > 0, p + ".TemplateId missing");
                    Range(r.ActiveTargetSeconds, 1, 3600, p + ".ActiveTargetSeconds");
                    if (id == 1 || id == 12) Require(r.Fixed, p + ".Fixed required");
                    var sockets = new HashSet<int>();
                    foreach (int chunk in Unique(r.ChunkIds, p + ".ChunkIds"))
                    {
                        if (!chunks.TryGetValue(chunk, out var c)) Errors.Add($"{p}.ChunkIds unknown {chunk}");
                        else if (!sockets.Add(c.Socket) && r.Fixed) Errors.Add(p + ".Fixed has multiple choices for a socket");
                    }
                    Require(sockets.SetEquals(new[] { 1, 2, 3 }), p + ".ChunkIds requires sockets 1,2,3");
                    if (r.Fixed)
                    {
                        var slots = new HashSet<int>();
                        foreach (int chunk in r.ChunkIds ?? Array.Empty<int>())
                        {
                            if (!chunks.TryGetValue(chunk, out var c) || c.SpawnSlotIds == null) continue;
                            if (id == 1 || id == 12) Require(c.PropIds?.Length == 0, p + ".ChunkIds must be open");
                            if (c.Socket != 2 || id == 1)
                                Require(c.SpawnSlotIds.Length > 0, p + ".SpawnSlotIds missing required slot");
                            foreach (int slot in c.SpawnSlotIds) Id(slots, slot, p + ".SpawnSlotIds");
                        }
                    }
                    var hazards = Unique(r.HazardIds, p + ".HazardIds", true);
                    Require(id >= 9 && id <= 11 ? hazards.SetEquals(new[] { CampaignRules.FallingFire }) : hazards.Count == 0,
                        p + ".HazardIds invalid falling fire schedule");
                    var packet = List(r.Packets, p + ".Packets");
                    foreach (int enemy in packet)
                    {
                        if (!enemies.TryGetValue(enemy, out var e)) Errors.Add($"{p}.Packets unknown enemy {enemy}");
                        else Require((e.Kind == EnemyKind.Boss) == (id == 12), p + ".Packets invalid boss placement");
                    }
                    if (id == 4) Require(packet.Length >= 2, p + ".Packets requires two sides");
                    if (id <= 4) Require(!packet.Contains((int)EnemyKind.Shield), p + ".Packets early shield");
                    if (id == 11) Require(packet.Take(3).Count(n => n == (int)EnemyKind.Shield) == 2 &&
                        packet.Take(3).Contains((int)EnemyKind.Gunner), p + ".Packets missing escort");
                    if (id == 5 || id == 8)
                        Require(packet.Count(n => enemies.TryGetValue(n, out var e) && e.Kind == EnemyKind.Shield)
                            >= (id == 5 ? 1 : 2), p + ".Packets missing scripted shield");
                    if (id == 12) Require(packet.Length == 1, p + ".Packets requires one boss");
                    if (id == 1)
                    {
                        var opening = new[] { EnemyKind.Gunner, EnemyKind.Axe, EnemyKind.Gunner, EnemyKind.Axe };
                        Require(packet.Length == opening.Length && packet.Select((n, i) =>
                            enemies.TryGetValue(n, out var e) && e.Kind == opening[i]).All(x => x),
                            p + ".Packets invalid opener");
                    }
                }

                var districts = new HashSet<int>();
                foreach (int id in Unique(book?.FallbackRoomIds, "Rooms.FallbackRoomIds"))
                {
                    if (!rooms.TryGetValue(id, out var r)) { Errors.Add($"FallbackRoomIds unknown {id}"); continue; }
                    Require(districts.Add(r.District), $"FallbackRoomIds duplicate district {r.District}");
                    Require(r.Fixed && r.HazardIds?.Length == 0 && r.ChunkIds?.All(n =>
                        chunks.TryGetValue(n, out var c) && c.PropIds?.Length == 0) == true,
                        $"FallbackRoomIds[{id}] must be fixed and open");
                }
                Require(districts.SetEquals(Enumerable.Range(1, fixture ? 1 : 3)),
                    "FallbackRoomIds requires one open preset per district");
            }

            void Cards(RewardBook book, StatBlock start, bool fixture)
            {
                var cards = Rows(book?.Cards, c => c.Id, "Rewards.Cards");
                var effects = new HashSet<RewardEffect>();
                var unlocks = new HashSet<int>();
                foreach (var c in cards.Values)
                {
                    string p = $"Cards[{c.Id}]";
                    if (!Enum.IsDefined(typeof(RewardEffect), c.Effect)) { Errors.Add(p + ".Effect invalid"); continue; }
                    Require(effects.Add(c.Effect), p + ".Effect duplicate");
                    int effect = (int)c.Effect;
                    Require(c.Id == effect, p + ".Id must match Effect");
                    var kind = effect <= 4 ? CardKind.Stat : effect <= 10 ? CardKind.Relic : CardKind.Supply;
                    Require(c.Kind == kind, p + ".Kind incompatible with Effect");
                    Range(c.Amount, 1, 1000, p + ".Amount");
                    int cap = c.Effect switch
                    {
                        RewardEffect.Vitality or RewardEffect.Mobility => 2,
                        RewardEffect.Damage or RewardEffect.Tempo => 3,
                        _ => 1
                    };
                    Range(c.RankCap, 1, cap, p + ".RankCap");
                    long gain = (long)c.Amount * c.RankCap;
                    bool feasible = c.Effect switch
                    {
                        RewardEffect.Vitality => start.MaxHp + gain <= 130,
                        RewardEffect.Damage => start.Damage + gain <= 16,
                        RewardEffect.Tempo => start.FireIntervalTicks - gain >= 13 &&
                            start.ManualReloadTicks - 6L * c.RankCap >= 51 && start.EmptyReloadTicks - 9L * c.RankCap >= 72,
                        RewardEffect.Mobility => start.WalkSpeed + gain <= 141 &&
                            start.DepthSpeed + 4L * c.RankCap <= 66 && start.RollCooldownTicks - 9L * c.RankCap >= 63,
                        _ => true
                    };
                    Require(feasible, p + ".Amount exceeds stat cap at RankCap");
                    int price = kind == CardKind.Relic ? Progression.Price(effect) : 0;
                    Require(c.SealPrice == price, $"{p}.SealPrice expected {price}");
                    Require(c.UnlockId == (price == 0 ? 0 : effect), p + ".UnlockId invalid");
                    if (c.UnlockId != 0) Id(unlocks, c.UnlockId, p + ".UnlockId");
                }
                foreach (var effect in new[] { RewardEffect.Damage, RewardEffect.Bell, RewardEffect.Mobility })
                    Require(effects.Contains(effect), $"Rewards missing opening effect {(int)effect}");
                Require(effects.Count == (fixture ? 3 : 13), "Rewards.Cards incomplete effect set");
                foreach (var pair in new[] { (book?.RelicIds, CardKind.Relic), (book?.SupplyIds, CardKind.Supply) })
                    Require(Unique(pair.Item1, $"Rewards.{pair.Item2}Ids", fixture).SetEquals(
                        cards.Values.Where(c => c.Kind == pair.Item2).Select(c => c.Id)),
                        $"Rewards.{pair.Item2}Ids do not match Cards");
            }
        }

        static GameRules Copy(GameRules r)
        {
            var boss = r.Enemies.Boss;
            var copy = new GameRules
            {
                Revision = r.Revision, Start = r.Start, TierRecoveryPct = r.TierRecoveryPct.ToArray(),
                Heal = new HealRule(r.Heal.NormalPct, r.Heal.ElevatedPct, r.Heal.ElevatedRoomIds.ToArray()),
                Weapons = r.Weapons.Select(w => new WeaponDef
                {
                    Id = w.Id, Damage = w.Damage, FireIntervalTicks = w.FireIntervalTicks,
                    ManualReloadTicks = w.ManualReloadTicks, EmptyReloadTicks = w.EmptyReloadTicks,
                    NearX = w.NearX, FarX = w.FarX, FarDamage = w.FarDamage
                }).ToArray(),
                Enemies = new EnemyBook
                {
                    Boss = boss == null ? null : new BossDef
                    {
                        Id = boss.Id, Hp = boss.Hp, PhaseHp = boss.PhaseHp, RestTicks = boss.RestTicks,
                        AboveHalf = boss.AboveHalf.ToArray(), BelowHalf = boss.BelowHalf.ToArray()
                    },
                    Enemies = r.Enemies.Enemies.Select(e => new EnemyDef
                    {
                        Id = e.Id, Kind = e.Kind, Hp = e.Hp, Speed = e.Speed, PreferRange = e.PreferRange,
                        BlockedWoodTicks = e.BlockedWoodTicks, Attacks = e.Attacks.Select(a => new AttackDef
                        {
                            Id = a.Id, Shape = a.Shape, LockTicks = a.LockTicks, RecoveryTicks = a.RecoveryTicks,
                            Damage = a.Damage, A = a.A, B = a.B
                        }).ToArray()
                    }).ToArray()
                },
                Rooms = new RoomBook
                {
                    FallbackRoomIds = r.Rooms.FallbackRoomIds.ToArray(),
                    Chunks = r.Rooms.Chunks.Select(c => new ChunkDef
                    {
                        Id = c.Id, Socket = c.Socket, PropIds = c.PropIds.ToArray(), SpawnSlotIds = c.SpawnSlotIds.ToArray()
                    }).ToArray(),
                    Rooms = r.Rooms.Rooms.Select(t => new RoomDef
                    {
                        Id = t.Id, District = t.District, TemplateId = t.TemplateId, Fixed = t.Fixed,
                        ActiveTargetSeconds = t.ActiveTargetSeconds, ChunkIds = t.ChunkIds.ToArray(),
                        HazardIds = t.HazardIds.ToArray(), Packets = t.Packets.ToArray()
                    }).ToArray()
                },
                Rewards = new RewardBook
                {
                    RelicIds = r.Rewards.RelicIds.ToArray(), SupplyIds = r.Rewards.SupplyIds.ToArray(),
                    Cards = r.Rewards.Cards.Select(c => new CardDef
                    {
                        Id = c.Id, Kind = c.Kind, Effect = c.Effect, Amount = c.Amount,
                        RankCap = c.RankCap, UnlockId = c.UnlockId, SealPrice = c.SealPrice
                    }).ToArray()
                }
            };
            if (r is GameRulesV4 v4)
                return new GameRulesV4 {
                    Start = copy.Start, TierRecoveryPct = copy.TierRecoveryPct, Heal = copy.Heal,
                    Weapons = copy.Weapons, Enemies = copy.Enemies, Rooms = copy.Rooms, Rewards = copy.Rewards,
                    Round2 = Round2Validation.Copy(v4.Round2),
                    Round3 = v4.Round3 == null ? null : new Round3Book {
                        Weapons = v4.Round3.Weapons?.Select(w => new WeaponSpecV4 {
                            WeaponId = w.WeaponId, Capacity = w.Capacity,
                            MeleeDamage = w.MeleeDamage, MeleeRange = w.MeleeRange,
                            MeleeIntervalTicks = w.MeleeIntervalTicks, MoveSpeedPct = w.MoveSpeedPct,
                            SlideCooldownDelta = w.SlideCooldownDelta, OverheatThreshold = w.OverheatThreshold,
                            BuffKind = w.BuffKind, DebuffKind = w.DebuffKind,
                            BuffDurationTicks = w.BuffDurationTicks, DebuffDurationTicks = w.DebuffDurationTicks
                        }).ToArray()
                    }
                };
            if (!(r is GameRulesV3 v3)) return copy;
            return new GameRulesV3 {
                Start = copy.Start, TierRecoveryPct = copy.TierRecoveryPct, Heal = copy.Heal,
                Weapons = copy.Weapons, Enemies = copy.Enemies, Rooms = copy.Rooms, Rewards = copy.Rewards,
                Round2 = Round2Validation.Copy(v3.Round2)
            };
        }
    }
}

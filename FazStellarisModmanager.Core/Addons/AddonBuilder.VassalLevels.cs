using System.Text;

namespace FazStellarisModmanager.Core.Addons;

/// <summary>
/// What Faz Addons writes for one custom subject type (see <see cref="AddonBuilder.VassalText(SubjectType, VassalCatalog, TechAddonCatalog)"/>),
/// each part as in its file and "" when the type doesn't write it: <see cref="Preset"/> is its block of
/// <see cref="AddonBuilder.VassalPresetsPath"/>; <see cref="Conditions"/> (its bonuses) and <see cref="SpecialistValue"/> (its specialist_type
/// value) are term values of <see cref="AddonBuilder.VassalGroupsPath"/>; <see cref="Specialist"/> is its block of
/// <see cref="AddonBuilder.VassalSpecialistsPath"/> and <see cref="Perks"/> its lines of <see cref="AddonBuilder.VassalPerksPath"/>.
/// <see cref="GameLines"/> holds the lines it adds to the game's term values, one per line as "&lt;value key&gt;: &lt;line&gt;": those of the
/// values it blocks (in its order, without values it can't block or listed twice), then naval_cap_unmodified's when it keeps its full
/// diplomatic weight.
/// </summary>
public sealed record VassalTypeText(string Preset, string Conditions, string SpecialistValue, string Specialist, string Perks, string GameLines = "");

// Subject type bonuses and levels: the hidden term whose values give a custom type its bonuses, the specialist type, perks and level-up messages
// of a custom type with levels, and the range lines of specialist levels.
public static partial class AddonBuilder
{
    // The hidden agreement term whose values give the custom types their bonuses; presets that don't list it are unaffected.
    const string ConditionsTerm = "faz_subject_conditions";

    const string SpecialistTypeTerm = "specialist_type";

    // A subject earns this much specialist experience per year at 100 loyalty (the game's 1200 for level II are "10 years").
    const int ExperiencePerYear = 120;

    // The game's own conversion time (@specialist_base_conversion_time).
    const int ConversionDays = 30;

    // The game's loyalty changes and AI acceptance for a specialist's preferred and opposed ethic (Bulwark's).
    const int LikedLoyalty = 5, LikedAcceptance = 25, DislikedLoyalty = -20, DislikedAcceptance = -100;

    /// <summary>
    /// What Faz Addons writes for one custom subject type, whether it has errors or not (the build leaves those out): its preset block, the
    /// term values, specialist and perks of its bonuses and levels, and the lines it adds to the game's term values (see
    /// <see cref="VassalTypeText"/>). The loyalty changes' ethics come from <paramref name="techs"/>.
    /// </summary>
    public static VassalTypeText VassalText(SubjectType type, VassalCatalog catalog, TechAddonCatalog techs) =>
        new(TypeBlock(type, catalog),
            HasBonuses(type) ? ConditionsBlock(type) : "",
            type.Levels is null ? "" : SpecialistValueBlock(type, type.Levels, techs),
            type.Levels is null ? "" : SpecialistBlock(type, type.Levels, techs),
            string.Concat(Perks(type).Select(PerkLine)),
            GameLines(type, catalog));

    static bool HasBonuses(SubjectType t) => (t.SubjectBonuses?.Count ?? 0) + (t.OverlordBonuses?.Count ?? 0) > 0;

    // A hidden term every generated type gets; a type with levels is its own specialist.
    static PresetTerm ForcedTerm(SubjectType type, PresetTerm term) =>
        type.Levels is not null && SameKey(term.Key, SpecialistTypeTerm) ? term with { Value = VassalValidator.SpecialistKey(type.Key) } : term;

    // A type's term values in VassalGroupsPath: the conditions of its bonuses, then the specialist_type value of its levels.
    static IEnumerable<string> TypeValueBlocks(SubjectType t, TechAddonCatalog techs)
    {
        if (HasBonuses(t)) yield return ConditionsBlock(t);
        if (t.Levels is { } levels) yield return SpecialistValueBlock(t, levels, techs);
    }

    /// <summary>
    /// The files of the custom types' bonuses and levels, in settings order: <see cref="VassalTermsPath"/> with the hidden term when any type has
    /// bonuses; for the types with levels, their specialist types in <see cref="VassalSpecialistsPath"/>, their perks in
    /// <see cref="VassalPerksPath"/> (when any level has bonuses), two level-up messages each in <see cref="VassalMessagesPath"/> and the
    /// sprites of their levels' boxes in <see cref="VassalTiersPath"/>.
    /// </summary>
    static IEnumerable<(string Path, byte[] Bytes)> LevelFiles(VassalBuild build, TechAddonCatalog techs)
    {
        if (build.Types.Any(HasBonuses))
            yield return (VassalTermsPath, Encoding.UTF8.GetBytes(ConditionsTerm + " = { term_type = discrete hidden = yes }" + Lf));
        var specialists = build.Types.Where(t => t.Levels is not null).ToList();
        if (specialists.Count == 0) yield break;
        yield return (VassalSpecialistsPath, Encoding.UTF8.GetBytes(string.Join(Lf, specialists.Select(t => SpecialistBlock(t, t.Levels!, techs)))));
        var perks = specialists.Select(t => string.Concat(Perks(t).Select(PerkLine))).Where(p => p.Length > 0).ToList();
        if (perks.Count > 0) yield return (VassalPerksPath, Encoding.UTF8.GetBytes(string.Join(Lf, perks)));
        yield return (VassalMessagesPath, Encoding.UTF8.GetBytes(string.Join(Lf, specialists.SelectMany(t => MessageBlocks(t, t.Levels!)))));
        yield return (VassalTiersPath, Encoding.UTF8.GetBytes(TierSprites(specialists)));
    }

    // The engine draws a specialist's level N in the specialist panel with GFX_specialist_tier_<specialist>_N_off (not reached) and _on
    // (reached), and main perks have no icon of their own, so without these sprites the levels show nothing. Each level of a custom type gets
    // the game's images of its icon's level N.
    static string TierSprites(IEnumerable<SubjectType> specialists)
    {
        var lines = new List<string> { "spriteTypes = {" };
        foreach (var t in specialists)
            for (var level = 1; level <= (t.Levels!.Steps?.Count ?? 0); level++)
                foreach (var state in new[] { "off", "on" })
                    lines.Add(Tab + "spriteType = { name = " + Quote + "GFX_specialist_tier_" + VassalValidator.SpecialistKey(t.Key) + "_" + Int(level) + "_" + state
                        + Quote + " textureFile = " + Quote + "gfx/interface/subjugation/specialist_tiers/specialist_tier_" + t.Levels.Icon + "_" + Int(level)
                        + "_" + state + ".dds" + Quote + " }");
        lines.Add("}");
        return string.Join(Lf, lines) + Lf;
    }

    // The bonuses as the game's own hidden term values give them: the subject's always, the overlord's once per subject (owner_modifier) or
    // once whatever the number of subjects (unique_owner_modifier), each block only with bonuses, listed in the Extra terms panel of each side
    // that has some.
    static string ConditionsBlock(SubjectType t)
    {
        var key = VassalValidator.ConditionsKey(t.Key);
        var overlord = t.OverlordBonuses ?? [];
        var lines = new List<string> { "term = " + ConditionsTerm, "possible = { agreement_preset = " + t.Key + " }" };
        foreach (var (name, bonuses) in new[]
        {
            ("target_modifier", t.SubjectBonuses ?? []),
            ("owner_modifier", overlord.Where(b => !b.Once).ToList()),
            ("unique_owner_modifier", overlord.Where(b => b.Once).ToList()),
        })
            if (bonuses.Count > 0) lines.Add(name + " = " + Modifiers(bonuses));
        if (t.SubjectBonuses is { Count: > 0 }) lines.Add("extra_term_text_subject = " + key + "_text");
        if (overlord.Count > 0) lines.Add("extra_term_text_overlord = " + key + "_text");
        return Block(key, lines);
    }

    // The specialist_type value that makes an agreement of the type convert its subject, with the game's loyalty changes for the liked and
    // disliked ethic (each with its fanatic and absolute variants), when set.
    static string SpecialistValueBlock(SubjectType t, SubjectLevels levels, TechAddonCatalog techs)
    {
        var key = VassalValidator.SpecialistKey(t.Key);
        var lines = new List<string> { "term = " + SpecialistTypeTerm };
        if (levels.LikedEthic is { Length: > 0 } liked) lines.Add(LoyaltyChange(liked, LikedLoyalty, LikedAcceptance, techs));
        if (levels.DislikedEthic is { Length: > 0 } disliked) lines.Add(LoyaltyChange(disliked, DislikedLoyalty, DislikedAcceptance, techs));
        lines.Add("activate_effect = { convert_to_specialist = " + key + " }");
        lines.Add("potential = { agreement_preset = " + t.Key + " }");
        return Block(key, lines);
    }

    static string LoyaltyChange(string ethic, int loyalty, int acceptance, TechAddonCatalog techs) =>
        "triggered_loyalty_change = { trigger = { target = { OR = {" + string.Concat(EthicKeys(ethic, techs).Select(k => " has_ethic = " + k))
        + " } } } loyalty_change = " + Int(loyalty) + " ai_acceptance = { subject = " + Int(acceptance) + " } }";

    // A regular ethic with its fanatic and absolute variants when the game has them (gestalt has none); an unknown ethic as written.
    static IEnumerable<string> EthicKeys(string ethic, TechAddonCatalog techs) =>
        techs.FindEthic(ethic) is { } info ? new[] { info.Key, info.FanaticKey, info.AbsoluteKey }.OfType<string>() : [ethic];

    // The specialist type in the game's layout: one of the game's specialist icons, the liked ethic as the preferred one, the game's conversion
    // time, and per level the experience to the next one (its years at 100 loyalty) and the perks that exist.
    static string SpecialistBlock(SubjectType t, SubjectLevels levels, TechAddonCatalog techs)
    {
        string T(int n) => string.Concat(Enumerable.Repeat(Tab, n));
        var steps = levels.Steps ?? [];
        var perks = Perks(t).ToList();
        var sprite = VassalCatalog.SpecialistSpritePrefix + levels.Icon;
        var lines = new List<string> { "icon = " + Quote + sprite + Quote, "icon_large = " + Quote + sprite + "_large" + Quote };
        if (levels.LikedEthic is { Length: > 0 } liked) lines.Add("preferred_ethic = " + (techs.FindEthic(liked)?.Key ?? liked));
        lines.Add("base_conversion_time = " + Int(ConversionDays));
        lines.Add("levels = {");
        for (var i = 0; i < steps.Count; i++)
        {
            lines.Add(Tab + "{");
            if (i + 1 < steps.Count)
                lines.Add(T(2) + "experience_needed_for_next_level = " + Int((int)Math.Round(steps[i + 1].Years * ExperiencePerYear, MidpointRounding.AwayFromZero)));
            lines.Add(T(2) + "perks = {" + string.Concat(perks.Where(p => p.Level == i + 1).Select(p => " " + p.Key)) + " }");
            lines.Add(Tab + "}");
        }
        lines.Add("}");
        return Block(VassalValidator.SpecialistKey(t.Key), lines);
    }

    // One perk of a level: a main perk, so the next level's replaces it.
    sealed record Perk(int Level, bool Overlord, string Key, IReadOnlyList<Bonus> Bonuses);

    // The perks of a type's levels, in level order, the subject's before the overlord's: one per level and side with bonuses.
    static IEnumerable<Perk> Perks(SubjectType t)
    {
        var steps = t.Levels?.Steps ?? [];
        for (var i = 0; i < steps.Count; i++)
        {
            if (steps[i].Subject is { Count: > 0 } subject) yield return new(i + 1, false, VassalValidator.PerkKey(t.Key, i + 1, overlord: false), subject);
            if (steps[i].Overlord is { Count: > 0 } overlord) yield return new(i + 1, true, VassalValidator.PerkKey(t.Key, i + 1, overlord: true), overlord);
        }
    }

    static string PerkLine(Perk p) =>
        p.Key + " = { main_perk = yes " + (p.Overlord ? "overlord_modifier" : "subject_modifier") + " = " + Modifiers(p.Bonuses) + " }" + Lf;

    // The level-up messages the engine sends the overlord and the subject, with the game's sound, ping and category.
    static IEnumerable<string> MessageBlocks(SubjectType t, SubjectLevels levels)
    {
        foreach (var who in new[] { "SUBJECT", "WE" })
            yield return Block("message_type",
            [
                "key = " + Quote + who + "_LEVEL_UP_" + VassalValidator.SpecialistKey(t.Key) + Quote,
                "icon = " + Quote + "GFX_message_" + levels.Icon + "_level_up" + Quote,
                "icon_frame = 1",
                "sound = " + Quote + "discovery" + Quote,
                "ping = " + Quote + "mixed_notification_green" + Quote,
                "category = diplomacy",
            ]);
    }

    // "{ modifier = value … }" in settings order.
    static string Modifiers(IEnumerable<Bonus> bonuses) => "{" + string.Concat(bonuses.Select(b => " " + b.Modifier + " = " + Number(b.Value))) + " }";

    // The names of the bonuses' term, and of each type's conditions, specialist, perks (see VassalValidator.PerkName) and level-up messages,
    // worded like the game's own.
    static string LevelsLocalisation(IReadOnlyList<SubjectType> types)
    {
        var sb = new StringBuilder();
        if (types.Any(HasBonuses)) sb.Append(Loc(ConditionsTerm, "Conditions"));
        foreach (var t in types)
        {
            if (HasBonuses(t))
            {
                var conditions = VassalValidator.ConditionsKey(t.Key);
                sb.Append(Loc(conditions, t.Name + " Conditions")).Append(Loc(conditions + "_text", "$MODIFIER$"));
            }
            if (t.Levels is null) continue;
            var key = VassalValidator.SpecialistKey(t.Key);
            sb.Append(Loc(key, t.Name)).Append(Loc(key + "_desc", t.Description))
                .Append(Loc(key + "_subject_modifier", t.Name)).Append(Loc(key + "_subject_modifier_desc", ""))
                .Append(Loc(key + "_overlord_modifier", t.Name + " Advisory")).Append(Loc(key + "_overlord_modifier_desc", ""));
            foreach (var p in Perks(t)) sb.Append(Loc(p.Key, VassalValidator.PerkName(t, p.Level, p.Overlord)));
            sb.Append(Loc("MESSAGE_SUBJECT_LEVEL_UP_" + key + "_TITLE", t.Name + " Specialist Subject Leveled Up"))
                .Append(Loc("MESSAGE_WE_LEVEL_UP_" + key + "_TITLE", t.Name + " $MESSAGE_WE_LEVEL_UP_TITLE$"));
        }
        return sb.ToString();
    }

    // ---- Range lines

    // One range line of a group: a type's range at level I, or (Tier 2 or 3) at that level of its specialist.
    sealed record TypeRange(string Preset, double Min, double Max, string? Specialist = null, int Tier = 1);

    static string RangeLine(TypeRange r, bool max) =>
        "modifier = { set = " + Number(max ? r.Max : r.Min) + " agreement_preset = " + r.Preset
        + (r.Tier >= 2 ? " has_active_specialization = " + r.Specialist + " specialist_tier = " + Int(r.Tier) : "") + " }";

    /// <summary>
    /// The range lines of a group, in the order Faz Addons writes them (the last matching one wins in game):
    /// <list type="bullet">
    /// <item>each built-in type change with a level I range for the group: that range, then a line for every later level of the game's
    /// specialist with the change's effective range there (see <see cref="EditLevelRanges"/>), as the level I line, coming after the game's own
    /// lines, would otherwise win at those levels too;</item>
    /// <item>each custom type: its level I range, then for a type with levels a line for every later level with that level's effective range
    /// (see <see cref="SubjectRanges.At(IReadOnlyList{GroupRange}, IReadOnlyList{SubjectLevel}, string, int)"/>), even one equal to the
    /// level before, so it doesn't matter whether specialist_tier means that level or that level and up. A level I range of 0 to 0 doesn't
    /// allow the group at any level: it is the one line. A type without a range for the group gets one 0 to 0 line when
    /// <paramref name="notAllowedWithoutRange"/>, else none (the group's base applies to it);</item>
    /// <item>last, the level ranges of built-in type changes without a level I range for the group (only the levels they have), where they
    /// still win at their level.</item>
    /// </list>
    /// </summary>
    static List<TypeRange> TypeRanges(string group, VassalBuild build, VassalCatalog catalog, bool notAllowedWithoutRange)
    {
        var ranges = new List<TypeRange>();
        var last = new List<TypeRange>();
        foreach (var e in build.TypeEdits)
        {
            if (RangeOf(e.Contribution, group) is { } r)
            {
                ranges.Add(new(e.Type, r.Min, r.Max));
                ranges.AddRange(EditLevelRanges(e, group, catalog, everyLevel: true));
            }
            else last.AddRange(EditLevelRanges(e, group, catalog, everyLevel: false));
        }
        foreach (var t in build.Types)
        {
            if (RangeOf(t.Contribution, group) is { } r)
            {
                ranges.Add(new(t.Key, r.Min, r.Max));
                if (SubjectRanges.IsNotAllowed(r)) continue;
                var steps = t.Levels?.Steps ?? [];
                for (var level = 2; level <= Math.Min(steps.Count, SubjectRanges.MaxLevels); level++)
                    if (SubjectRanges.At(t.Contribution, steps, group, level) is { } at)
                        ranges.Add(new(t.Key, at.Min, at.Max, VassalValidator.SpecialistKey(t.Key), level));
            }
            else if (notAllowedWithoutRange) ranges.Add(new(t.Key, 0, 0));
        }
        ranges.AddRange(last);
        return ranges;
    }

    /// <summary>
    /// The range lines of a built-in type change with levels (none without) for a group, at the levels of the preset's specialist, in level
    /// order. With <paramref name="everyLevel"/> (the change has a level I line for the group), every level from II to the specialist's count
    /// gets its effective range: the change's entry for that level, else the game's range there (<see cref="SubjectRanges.AtEdit"/>), or in a
    /// custom group, which has no levels in the game, the change's level I range (<see cref="SubjectRanges.AtEditCustom"/>). Otherwise only
    /// the levels with an entry get a line. Level entries without ranges count as none (<see cref="SubjectRanges.HasLevelRanges"/>).
    /// </summary>
    static IEnumerable<TypeRange> EditLevelRanges(TypeEdit e, string group, VassalCatalog catalog, bool everyLevel)
    {
        if (!SubjectRanges.HasLevelRanges(e.Levels) || catalog.FindPreset(e.Type)?.Specialist is not { } specialist) yield break;
        var levels = e.Levels!;
        if (!everyLevel)
        {
            foreach (var level in levels.OrderBy(l => l.Level))
                if (RangeOf(level.Contribution, group) is { } r) yield return new(e.Type, r.Min, r.Max, specialist, level.Level);
            yield break;
        }
        var game = catalog.FindGroup(group);
        var count = Math.Min(catalog.FindSpecialist(specialist)?.LevelCount ?? 0, SubjectRanges.MaxLevels);
        for (var n = 2; n <= count; n++)
        {
            var range = game is not null
                ? SubjectRanges.AtEdit(e.Contribution, levels, game, e.Type, n)
                : SubjectRanges.AtEditCustom(e.Contribution, levels, group, n)!;
            yield return new(e.Type, range.Min, range.Max, specialist, n);
        }
    }

    static GroupRange? RangeOf(IReadOnlyList<GroupRange>? ranges, string group) => (ranges ?? []).FirstOrDefault(r => SameKey(r.Group, group));
}

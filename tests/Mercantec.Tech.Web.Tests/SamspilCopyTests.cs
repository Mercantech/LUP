using Mercantec.Tech.Web.Components;

namespace Mercantec.Tech.Web.Tests;

public sealed class SamspilCopyTests
{
    [Theory]
    [InlineData("INTJ", 0, "Arkitekt", "analysts", "Analytikere", "Systemtænkning;Selvstændig fordybelse;Langsigtet overblik")]
    [InlineData("INTP", 1, "Logiker", "analysts", "Analytikere", "Dyb analyse;Nysgerrighed;Præcise forklaringer")]
    [InlineData("ENTJ", 2, "Kommandør", "analysts", "Analytikere", "Prioritering;Beslutningskraft;Koordinering")]
    [InlineData("ENTP", 3, "Debattør", "analysts", "Analytikere", "Idérigdom;Kritiske spørgsmål;Fleksibilitet")]
    [InlineData("INFJ", 4, "Fortaler", "diplomats", "Diplomater", "Helhedsblik;Lyttende samarbejde;Formålsbevidsthed")]
    [InlineData("INFP", 5, "Mægler", "diplomats", "Diplomater", "Indlevelse;Kreativitet;Sans for værdier")]
    [InlineData("ENFJ", 6, "Protagonist", "diplomats", "Diplomater", "Facilitering;Motivation;Opmærksomhed på andre")]
    [InlineData("ENFP", 7, "Aktivist", "diplomats", "Diplomater", "Engagement;Nye forbindelser;Åbenhed")]
    [InlineData("ISTJ", 8, "Logistiker", "sentinels", "Vogtere", "Pålidelighed;Detaljesans;Systematik")]
    [InlineData("ISFJ", 9, "Beskytter", "sentinels", "Vogtere", "Omsorg;Vedholdenhed;Praktisk opfølgning")]
    [InlineData("ESTJ", 10, "Leder", "sentinels", "Vogtere", "Planlægning;Tydelighed;Gennemførelse")]
    [InlineData("ESFJ", 11, "Konsul", "sentinels", "Vogtere", "Samarbejde;Opfølgning;Tydelig kommunikation")]
    [InlineData("ISTP", 12, "Virtuos", "explorers", "Udforskere", "Fejlfinding;Praktiske eksperimenter;Ro i handling")]
    [InlineData("ISFP", 13, "Eventyrer", "explorers", "Udforskere", "Sans for oplevelse;Tilpasning;Praktisk kreativitet")]
    [InlineData("ESTP", 14, "Entreprenør", "explorers", "Udforskere", "Handlekraft;Tilpasning;Hurtig afprøvning")]
    [InlineData("ESFP", 15, "Entertainer", "explorers", "Udforskere", "Nærvær;Formidling;Praktisk samarbejde")]
    public void Gallery_metadata_matches_Samspil(string code, int portrait, string name, string family, string familyName, string strengths)
    {
        var copy = SamspilCopy.For(code);
        Assert.Equal(portrait, Assert.Single(copy.Portraits));
        Assert.Equal(name, copy.Name);
        Assert.Equal(family, copy.Family);
        Assert.Equal(familyName, copy.FamilyName);
        Assert.Equal(strengths.Split(';'), copy.Strengths);
        Assert.StartsWith("Du ", copy.Tagline);
        Assert.StartsWith("Jeg ", copy.Suggestion);
    }

    // Snapshot of familyForCode and neighborTypeCodes in Samspil's engine.js.
    // These are gallery indices, not alphabetical order or the first four matches.
    public static TheoryData<string, string, int[]> Midpoints => new()
    {
        { "ENTX", "analysts", [2, 3] },
        { "ENFX", "diplomats", [6, 7] },
        { "ENXJ", "balanced", [2, 6] },
        { "ENXP", "balanced", [3, 7] },
        { "ENXX", "balanced", [2, 3, 6, 7] },
        { "ESTX", "balanced", [10, 14] },
        { "ESFX", "balanced", [11, 15] },
        { "ESXJ", "sentinels", [10, 11] },
        { "ESXP", "explorers", [14, 15] },
        { "ESXX", "balanced", [10, 14, 11, 15] },
        { "EXTJ", "balanced", [2, 10] },
        { "EXTP", "balanced", [3, 14] },
        { "EXTX", "balanced", [2, 3, 10, 14] },
        { "EXFJ", "balanced", [6, 11] },
        { "EXFP", "balanced", [7, 15] },
        { "EXFX", "balanced", [6, 7, 11, 15] },
        { "EXXJ", "balanced", [2, 6, 10, 11] },
        { "EXXP", "balanced", [3, 7, 14, 15] },
        { "EXXX", "balanced", [3, 7, 14, 15] },
        { "INTX", "analysts", [0, 1] },
        { "INFX", "diplomats", [4, 5] },
        { "INXJ", "balanced", [0, 4] },
        { "INXP", "balanced", [1, 5] },
        { "INXX", "balanced", [0, 1, 4, 5] },
        { "ISTX", "balanced", [8, 12] },
        { "ISFX", "balanced", [9, 13] },
        { "ISXJ", "sentinels", [8, 9] },
        { "ISXP", "explorers", [12, 13] },
        { "ISXX", "balanced", [8, 12, 9, 13] },
        { "IXTJ", "balanced", [0, 8] },
        { "IXTP", "balanced", [1, 12] },
        { "IXTX", "balanced", [0, 1, 8, 12] },
        { "IXFJ", "balanced", [4, 9] },
        { "IXFP", "balanced", [5, 13] },
        { "IXFX", "balanced", [4, 5, 9, 13] },
        { "IXXJ", "balanced", [0, 4, 8, 9] },
        { "IXXP", "balanced", [1, 5, 12, 13] },
        { "IXXX", "balanced", [1, 5, 12, 13] },
        { "XNTJ", "analysts", [2, 0] },
        { "XNTP", "analysts", [3, 1] },
        { "XNTX", "analysts", [2, 3, 0, 1] },
        { "XNFJ", "diplomats", [6, 4] },
        { "XNFP", "diplomats", [7, 5] },
        { "XNFX", "diplomats", [6, 7, 4, 5] },
        { "XNXJ", "balanced", [2, 6, 0, 4] },
        { "XNXP", "balanced", [3, 7, 1, 5] },
        { "XNXX", "balanced", [3, 7, 1, 5] },
        { "XSTJ", "sentinels", [10, 8] },
        { "XSTP", "explorers", [14, 12] },
        { "XSTX", "balanced", [10, 14, 8, 12] },
        { "XSFJ", "sentinels", [11, 9] },
        { "XSFP", "explorers", [15, 13] },
        { "XSFX", "balanced", [11, 15, 9, 13] },
        { "XSXJ", "sentinels", [10, 11, 8, 9] },
        { "XSXP", "explorers", [14, 15, 12, 13] },
        { "XSXX", "balanced", [14, 15, 12, 13] },
        { "XXTJ", "balanced", [2, 10, 0, 8] },
        { "XXTP", "balanced", [3, 14, 1, 12] },
        { "XXTX", "balanced", [3, 14, 1, 12] },
        { "XXFJ", "balanced", [6, 11, 4, 9] },
        { "XXFP", "balanced", [7, 15, 5, 13] },
        { "XXFX", "balanced", [7, 15, 5, 13] },
        { "XXXJ", "balanced", [6, 11, 4, 9] },
        { "XXXP", "balanced", [7, 15, 5, 13] },
        { "XXXX", "balanced", [6, 11, 4, 9] },
    };

    [Theory]
    [MemberData(nameof(Midpoints))]
    public void Midpoints_show_matching_neighbours_without_assigning_their_traits(string code, string family, int[] portraits)
    {
        var copy = SamspilCopy.For(code);
        Assert.Equal("Midterprofil", copy.Name);
        Assert.Equal(family, copy.Family);
        Assert.Equal(family == "balanced", copy.FamilyName == "Flere familier");
        Assert.Equal(portraits, copy.Portraits);
        Assert.Empty(copy.Strengths);
        Assert.Contains("midt mellem to præferencer", copy.Tagline);
        Assert.StartsWith("Jeg ", copy.Suggestion);
    }
}

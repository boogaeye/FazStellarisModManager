using System.Text;
using FazStellarisModmanager.Core.Saves;

namespace FazStellarisModmanager.Tests;

public class GamestateScannerStandingTests
{
    static SaveCountry Country(int id, string own = "", string community = "leader=0", string species = "class=\"MAM\"") =>
        GamestateScanner.Scan(Encoding.UTF8.GetBytes($$"""
            player={ { name="Host" country=0 } }
            species_db={ 11={ {{species}} traits={ trait="trait_psionic" } } 12={ class="REP" } }
            country=
            {
            	0={ type="default" founder_species_ref=11 {{own}} }
            	1={ type="default" founder_species_ref=12 graphical_culture="avian_01" }
            }
            megastructures={ 5={ type="think_tank_3" owner=0 } 6={ type="gateway_final" owner=1 } }
            galactic_community={ {{community}} members={ 0 1 } }
            """)).Countries.Single(c => c.Id == id);

    [Fact]
    public void Reads_what_conditions_ask_about()
    {
        var s = Country(0, """
            graphical_culture="psionic_01" is_nomadic=yes
            variables={ can_ehof_supermassive=2 my_var=-3.5 odd="text" }
            policy_flags={ "slavery_allowed" "unrestricted_wars" }
            crisis_progression={ path="nemesis_path" level="crisis_level_1" level="crisis_level_2" objective={ objective="x" progress=3 } }
            subjects={ 6 } federation=2
            """).Standing!;

        Assert.Equal("psionic_01", s.GraphicalCulture);
        Assert.True(s.IsNomadic);
        Assert.Equal(2, s.Variables.Count);
        Assert.Equal(2, s.Variables["CAN_ehof_supermassive"]);
        Assert.Equal(-3.5, s.Variables["my_var"]);
        Assert.Equal(["slavery_allowed", "unrestricted_wars"], s.PolicyFlags);
        Assert.Equal(["crisis_level_1", "crisis_level_2"], s.CrisisLevels);
        Assert.True(s.HasSubjects);
        Assert.False(s.IsSubject);
        Assert.True(s.InFederation);
        Assert.True(s.IsCustodian);
        Assert.False(s.IsEmperor);
        Assert.Equal("MAM", s.FounderClass);
        Assert.Equal(["think_tank_3"], s.Megastructures);
    }

    [Fact]
    public void Missing_fields_mean_none()
    {
        var s = Country(0, "subjects={ }", community: "leader=1", species: "").Standing!;
        Assert.Null(s.GraphicalCulture);
        Assert.False(s.IsNomadic);
        Assert.Empty(s.Variables);
        Assert.Empty(s.PolicyFlags);
        Assert.Empty(s.CrisisLevels);
        Assert.False(s.HasSubjects);
        Assert.False(s.IsSubject);
        Assert.False(s.InFederation);
        Assert.False(s.IsCustodian);
        Assert.False(s.IsEmperor);
        Assert.Null(s.FounderClass);
    }

    [Fact]
    public void Overlord_federation_none_and_emperor()
    {
        var s = Country(0, "overlord=1 federation=4294967295", community: "leader=0 empire=yes").Standing!;
        Assert.True(s.IsSubject);
        Assert.False(s.InFederation);
        Assert.False(s.IsCustodian);
        Assert.True(s.IsEmperor);
    }

    [Fact]
    public void Only_player_countries_have_a_standing() => Assert.Null(Country(1).Standing);
}

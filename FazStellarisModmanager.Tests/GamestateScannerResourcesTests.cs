using System.Text;
using FazStellarisModmanager.Core.Saves;

namespace FazStellarisModmanager.Tests;

public class GamestateScannerResourcesTests
{
    const string State = """
        player={ { name="Host" country=0 } }
        country=
        {
        	0=
        	{
        		modules={ standard_leader_module={ leaders={ 1 2 } } standard_economy_module={ resources={ energy=100.5 minerals=50 acot_sr_dark_energy=9.5 } } }
        		budget={ current_month={ income={ country_base={ energy=999 } } } last_month={ income={ country_base={ energy=20 physics_research=12 } planet_buildings={ energy=133.9 } } expenses={ planet_buildings={ energy=317.9 } none={ energy=3 } } balance={ country_base={ energy=20 } } trade_income={ monthly_trades={ trade=6 } } trade_expenses={ monthly_trades={ energy=22 } } } }
        		victory_rank=1
        	}
        	1=
        	{
        		modules={ standard_economy_module={ resources={ energy=5 } } }
        		budget={ last_month={ income={ x={ energy=2 } } expenses={ } } }
        	}
        	2=
        	{
        		victory_rank=3
        	}
        }
        """;

    static SaveCountry Country(int id) => GamestateScanner.ScanAll(Encoding.UTF8.GetBytes(State)).Countries.Single(c => c.Id == id);

    [Fact]
    public void Stockpiles_come_from_the_economy_module()
    {
        var r = Country(0).Resources!;
        Assert.Equal(100.5, r["energy"].Stockpile);
        Assert.Equal(9.5, r["acot_sr_dark_energy"].Stockpile);
        Assert.Equal(new ResourceAmounts(50, 0), r["minerals"]);
    }

    [Fact]
    public void Net_is_last_month_income_minus_expenses_with_monthly_trades()
    {
        var r = Country(0).Resources!;
        Assert.Equal(-189.0, r["energy"].Net, 6);
        Assert.Equal(new ResourceAmounts(null, 6), r["trade"]);
        Assert.Equal(new ResourceAmounts(null, 12), r["physics_research"]);
    }

    [Fact]
    public void Player_country_keeps_budget_lines_with_monthly_trades()
    {
        var b = Country(0).Budget!;
        Assert.Equal(4, b.Income.Count);
        Assert.Contains(b.Income, l => l == new BudgetLine("country_base", "energy", 20));
        Assert.Contains(b.Income, l => l == new BudgetLine("country_base", "physics_research", 12));
        Assert.Contains(b.Income, l => l == new BudgetLine("planet_buildings", "energy", 133.9));
        Assert.Contains(b.Income, l => l == new BudgetLine("monthly_trades", "trade", 6));
        Assert.Equal(3, b.Expenses.Count);
        Assert.Contains(b.Expenses, l => l == new BudgetLine("planet_buildings", "energy", 317.9));
        Assert.Contains(b.Expenses, l => l == new BudgetLine("none", "energy", 3));
        Assert.Contains(b.Expenses, l => l == new BudgetLine("monthly_trades", "energy", 22));
    }

    [Fact]
    public void Other_countries_get_resources_but_no_budget()
    {
        var c = Country(1);
        Assert.Equal(new ResourceAmounts(5, 2), c.Resources!["energy"]);
        Assert.Null(c.Budget);
    }

    [Fact]
    public void Country_without_modules_or_budget_has_empty_resources()
    {
        var c = Country(2);
        Assert.NotNull(c.Resources);
        Assert.Empty(c.Resources!);
        Assert.Null(c.Budget);
    }

    [Fact]
    public void Tech_scan_reads_no_resources()
    {
        var (_, countries) = GamestateScanner.ScanTechs(Encoding.UTF8.GetBytes(State));
        Assert.Null(countries.Single(c => c.Id == 0).Resources);
    }
}

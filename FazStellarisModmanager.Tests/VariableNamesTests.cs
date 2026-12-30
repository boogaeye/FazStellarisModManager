using FazStellarisModmanager.Core.Addons;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

public class VariableNamesTests
{
    static IEnumerable<(string, string, string)> Find(MarketFixture f) =>
        VariableNames.Find(f.Sources, f.Warnings).Select(v => (v.Name, v.SourceName, v.File));

    [Fact]
    public void Names_come_from_the_variable_effects_and_triggers_of_events_and_common()
    {
        using var f = new MarketFixture()
            .Base("events/a.txt", """
                country_event = {
                	trigger = { is_variable_set = checked_if_set  check_variable = { which = "quoted" value > 2 } }
                	immediate = {
                		set_variable={which=tight value=1}
                		change_variable = {
                			value = 1
                			which = later_in_the_block
                		}
                		subtract_variable = { which = subtracted value = 1 }
                	}
                }
                """)
            .Base("common/scripted_effects/b.txt", "x = { check_variable = { which = in_common value = 1 } }")
            .Base("interface/c.txt", "set_variable = { which = elsewhere value = 1 }");

        Assert.Equal(["checked_if_set", "in_common", "later_in_the_block", "quoted", "subtracted", "tight"], Find(f).Select(v => v.Item1));
        Assert.Empty(f.Warnings);
    }

    [Fact]
    public void Each_name_is_listed_once_with_the_first_source_that_uses_it()
    {
        using var f = new MarketFixture()
            .Base("events/z.txt", "x = { set_variable = { which = shared value = 1 } }")
            .Mod("Mod A", "events/a.txt", "x = { set_variable = { which = SHARED value = 1 } set_variable = { which = own value = 1 } }")
            .Mod("Mod B", "common/a.txt", "x = { set_variable = { which = own value = 1 } }");

        Assert.Equal([("own", "Mod A", "events/a.txt"), ("shared", "Base game", "events/z.txt")], Find(f));
    }

    [Fact]
    public void A_file_a_later_mod_replaces_does_not_count()
    {
        using var f = new MarketFixture()
            .Base("events/a.txt", "x = { set_variable = { which = old value = 1 } }")
            .Mod("Mod A", "events/a.txt", "x = { set_variable = { which = new value = 1 } }");

        Assert.Equal([("new", "Mod A", "events/a.txt")], Find(f));
    }

    [Fact]
    public void Names_on_other_objects_parameters_and_comments_are_left_out()
    {
        using var f = new MarketFixture().Base("events/a.txt", """
            # set_variable = { which = commented value = 1 }
            x = {
            	set_variable = { which = from.other value = 1 }
            	set_variable = { which = $NAME$ value = 1 }
            	set_variable = { which = part_$NAME$ value = 1 }
            	set_variable = { which = event_target:a.b value = 1 }
            	set_variable = { which = ring@root value = 1 }
            	is_variable_set = @constant
            	not_set_variable_at_all = { which = other_effect value = 1 }
            	set_variable = { which = kept value = other_name } # set_variable = { which = after value = 1 }
            }
            """);

        Assert.Equal(["kept"], Find(f).Select(v => v.Item1));
    }
}

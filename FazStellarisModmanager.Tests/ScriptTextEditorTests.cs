using FazStellarisModmanager.Core.Addons;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

public class ScriptTextEditorTests
{
    static readonly string Lf = MarketFixture.Lf;
    static readonly string Crlf = MarketFixture.Crlf;
    static readonly string Tab = ((char)9).ToString();
    static readonly string Q = ((char)34).ToString();

    [Fact]
    public void Finds_top_level_blocks_past_comments_quotes_and_nesting()
    {
        var text = MarketFixture.LfText("""
            # energy = { in a comment }
            wrapper = { energy = { nested = yes } }
            energy = {
            	name = "a } brace"
            	sub = { x = 1 }
            }
            "energy" = { second = yes }
            """);

        var blocks = ScriptTextEditor.FindBlocks(text, "ENERGY");

        Assert.Equal(2, blocks.Count);
        var first = text[blocks[0].Open..(blocks[0].Close + 1)];
        Assert.Equal("{" + Lf + Tab + "name = " + Q + "a } brace" + Q + Lf + Tab + "sub = { x = 1 }" + Lf + "}", first);
        Assert.Equal("{ second = yes }", text[blocks[1].Open..(blocks[1].Close + 1)]);
        Assert.Empty(ScriptTextEditor.FindBlocks(text, "nested"));
    }

    [Fact]
    public void An_escaped_quote_does_not_end_the_string()
    {
        var bs = ((char)92).ToString();
        var text = "a = { desc = " + Q + "say " + bs + Q + "}" + bs + Q + " now" + Q + " x = 1 }";

        Assert.Equal(text.Replace("x = 1", "x = 2"), ScriptTextEditor.SetValue(text, "a", "x", "2"));
    }

    [Fact]
    public void Replaces_only_direct_entries_of_the_block()
    {
        var text = "minerals = { max = 15000 dynamic_capacity = { max = 5 } } other = { max = 7 }";

        Assert.Equal("minerals = { max = 30000 dynamic_capacity = { max = 5 } } other = { max = 7 }",
            ScriptTextEditor.SetValue(text, "minerals", "max", "30000"));
    }

    [Fact]
    public void Replaces_every_occurrence_in_every_block_with_the_key()
    {
        var text = "a = { x = 1 x=2 } b = { x = 3 } a = { y = 1 }";

        Assert.Equal("a = { x = 9 x=9 } b = { x = 3 } a = {" + Lf + Tab + "x = 9 y = 1 }", ScriptTextEditor.SetValue(text, "a", "x", "9"));
    }

    [Fact]
    public void Replaces_quoted_and_block_values()
    {
        var text = "a = { tags = { x y } name = " + Q + "old" + Q + " }";

        var edited = ScriptTextEditor.SetValue(ScriptTextEditor.SetValue(text, "a", "tags", "yes"), "a", "name", "new");

        Assert.Equal("a = { tags = yes name = new }", edited);
    }

    [Fact]
    public void Inserts_a_missing_key_after_the_brace_with_the_files_line_ending()
    {
        var text = "# x" + Crlf + "a = {" + Crlf + Tab + "x = 1" + Crlf + "}" + Crlf;

        Assert.Equal("# x" + Crlf + "a = {" + Crlf + Tab + "y = 2" + Crlf + Tab + "x = 1" + Crlf + "}" + Crlf,
            ScriptTextEditor.SetValue(text, "a", "y", "2"));
    }

    [Fact]
    public void A_missing_block_leaves_the_text_unchanged()
    {
        var text = "a = { x = 1 }";

        Assert.Same(text, ScriptTextEditor.SetValue(text, "b", "x", "2"));
    }

    [Theory]
    [InlineData("crlf-first", true)]
    [InlineData("lf-first", false)]
    [InlineData("none", false)]
    public void Line_ending_comes_from_the_first_line_break(string kind, bool crlf)
    {
        var text = kind switch
        {
            "crlf-first" => "x" + Crlf + "y" + Lf,
            "lf-first" => "x" + Lf + "y" + Crlf,
            _ => "x",
        };

        Assert.Equal(crlf ? Crlf : Lf, ScriptTextEditor.LineEnding(text));
    }

    [Fact]
    public void Inner_block_texts_are_the_raw_contents_of_each_blocks_last_direct_entry()
    {
        var text = MarketFixture.LfText("""
            # p = { potential = { in a comment } }
            p = {
            	potential = { a = 1 }
            	sub = { potential = { nested = yes } }
            	potential = {
            		b = "} brace" # }
            	}
            }
            q = { potential = { x } }
            r = { other = { } }
            q = { y = 1 }
            "s" = { potential = { } }
            """);

        var texts = ScriptTextEditor.InnerBlockTexts(text, "POTENTIAL");

        Assert.Equal(["p", "s"], texts.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(Lf + Tab + Tab + "b = " + Q + "} brace" + Q + " # }" + Lf + Tab, texts["P"]);
        Assert.Equal(" ", texts["s"]);
        Assert.Equal(" x ", ScriptTextEditor.InnerBlockTexts("q = { potential = { x }", "potential")["q"]);
        Assert.Equal(" x", ScriptTextEditor.InnerBlockTexts("q = { potential = { x", "potential")["q"]);
    }

    [Fact]
    public void Block_entries_are_the_direct_keyed_entries_and_bare_items_with_their_spans()
    {
        var text = "g = { term = x # c }" + Lf + Tab + "items = { a " + Q + "b c" + Q + " { key = k } }" + Lf + Tab + "bad = = y" + Lf + Tab + "z = { } }";
        var open = ScriptTextEditor.FindBlocks(text, "g")[0].Open;

        var (entries, close) = ScriptTextEditor.BlockEntries(text, open);

        Assert.Equal(text.Length - 1, close);
        Assert.Equal(["term", "items", "y", "z"], entries.Select(e => e.Key ?? text[e.ValueStart..e.ValueEnd]));
        Assert.Equal("x", text[entries[0].ValueStart..entries[0].ValueEnd]);
        Assert.False(entries[0].IsBlock);
        Assert.Equal(text.IndexOf("items", StringComparison.Ordinal), entries[1].Start);
        Assert.Equal("{ a " + Q + "b c" + Q + " { key = k } }", text[entries[1].ValueStart..entries[1].ValueEnd]);
        Assert.True(entries[1].IsBlock);
        var (items, itemsClose) = ScriptTextEditor.BlockEntries(text, entries[1].ValueStart);
        Assert.Equal([null, null, null], items.Select(i => i.Key));
        Assert.Equal(["a", Q + "b c" + Q, "{ key = k }"], items.Select(i => text[i.ValueStart..i.ValueEnd]));
        Assert.Equal([false, false, true], items.Select(i => i.IsBlock));
        Assert.Equal('}', text[itemsClose]);
        var none = ScriptTextEditor.BlockEntries(text, open + 1); // not a '{'
        Assert.Empty(none.Entries);
        Assert.Equal(-1, none.Close);
    }

    [Fact]
    public void Block_entries_of_an_unclosed_block_run_to_the_end()
    {
        var (entries, close) = ScriptTextEditor.BlockEntries("a = { b = { c", 4);

        Assert.Equal(13, close);
        Assert.Equal(13, Assert.Single(entries).ValueEnd);
    }
}

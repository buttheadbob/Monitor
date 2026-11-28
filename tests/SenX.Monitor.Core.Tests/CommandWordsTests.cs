using System;
using SenX.Monitor.Core;
using Xunit;

namespace SenX.Monitor.Core.Tests;

public sealed class CommandWordsTests
{
    private static readonly string[] WordsIll = { "ill" };
    private static readonly string[] WordsIllIll = { "ill", "ill" };
    private static readonly string[] WordsOff = { "off" };
    private static readonly string[] WordsOn = { "on" };
    private static readonly string[] WordsOnitorEverythingOn = { "onitor", "everything", "on" };
    private static readonly string[] WordsSecs3Top5 = { "--secs=3", "--top=5" };
    private static readonly string[] WordsTest = { "test" };
    private static readonly string[] WordsTestTest = { "test", "test" };
    private static readonly string[] WordsTestingRig = { "testing", "rig" };
    private static readonly string[] WordsTorTest = { "tor", "test" };
    private static readonly string[] WordsTorTestTorTest = { "tor", "test", "tor", "test" };

    [Fact]
    public void Words_Torch_found_properly_are_left_alone()
    {
        Assert.Equal(WordsSecs3Top5, CaptureArgs.WordsAfter("monitor grids", WordsSecs3Top5));
        Assert.Equal(WordsOff, CaptureArgs.WordsAfter("monitor everything", WordsOff));
        Assert.Empty(CaptureArgs.WordsAfter("monitor status", Array.Empty<string>()));
    }

    [Fact]
    public void A_word_found_inside_the_root_gets_the_command_back_off_it()
    {
        Assert.Equal(WordsOn, CaptureArgs.WordsAfter("monitor everything", WordsOnitorEverythingOn));
    }

    [Fact]
    public void A_word_found_in_the_command_name_loses_only_that()
    {
        Assert.Equal(WordsTest, CaptureArgs.WordsAfter("monitor test", WordsTestTest));
        Assert.Equal(WordsIll, CaptureArgs.WordsAfter("monitor drill", WordsIllIll));
    }

    [Fact]
    public void A_name_that_repeats_the_command_keeps_its_own_words()
    {
        Assert.Equal(WordsTorTest, CaptureArgs.WordsAfter("monitor test", WordsTorTestTorTest));
    }

    [Fact]
    public void A_word_merely_starting_like_the_command_is_kept()
    {
        Assert.Equal(WordsOn, CaptureArgs.WordsAfter("monitor drill", WordsOn));
        Assert.Equal(WordsTestingRig, CaptureArgs.WordsAfter("monitor test", WordsTestingRig));
    }
}

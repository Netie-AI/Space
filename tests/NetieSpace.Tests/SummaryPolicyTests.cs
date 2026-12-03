using System.Text.Json;
using NetieSpace.Helpers;
using NetieSpace.Models;
using NetieSpace.Services;

namespace NetieSpace.Tests;

/// <summary>SP-SUM: the AI summary is optional (Off by default) and concrete, in the document's language.</summary>
public class SummaryPolicyTests
{
    [Fact]
    public void AutoSummary_DefaultsToOff_WhenUnset()
    {
        Assert.Equal(AutoSummaryMode.Off, SummaryPolicy.ParseAutoSummary(null));
        Assert.Equal(AutoSummaryMode.Off, SummaryPolicy.ParseAutoSummary(""));
        Assert.Equal(AutoSummaryMode.Off, default(AutoSummaryMode));
    }

    [Theory]
    [InlineData("On", AutoSummaryMode.On)]
    [InlineData(" on ", AutoSummaryMode.On)]
    [InlineData("1", AutoSummaryMode.On)]
    [InlineData("Off", AutoSummaryMode.Off)]
    [InlineData("0", AutoSummaryMode.Off)]
    [InlineData("onn", AutoSummaryMode.Off)]
    public void AutoSummary_OnlyAnExplicitOnTurnsItOn(string raw, AutoSummaryMode expected) =>
        Assert.Equal(expected, SummaryPolicy.ParseAutoSummary(raw));

    [Fact]
    public void AutoSummary_RoundTripsThroughItsText()
    {
        foreach (var mode in new[] { AutoSummaryMode.Off, AutoSummaryMode.On })
            Assert.Equal(mode, SummaryPolicy.ParseAutoSummary(SummaryPolicy.FormatAutoSummary(mode)));
    }

    [Theory]
    [InlineData(PreviewKind.Pdf)]
    [InlineData(PreviewKind.Office)]
    [InlineData(PreviewKind.Text)]
    [InlineData(PreviewKind.Markdown)]
    public void Off_MeansNoAiCallOnPeek(PreviewKind kind)
    {
        Assert.False(SummaryPolicy.SummarizeOnOpen(kind, AutoSummaryMode.Off));
        Assert.True(SummaryPolicy.SummarizeOnOpen(kind, AutoSummaryMode.On));
    }

    [Theory]
    [InlineData(PreviewKind.Image)]
    [InlineData(PreviewKind.Video)]
    public void PicturesAndClips_StayOnDemand_EvenWhenOn(PreviewKind kind) =>
        Assert.False(SummaryPolicy.SummarizeOnOpen(kind, AutoSummaryMode.On));

    [Fact]
    public void DefaultPrompt_IsTheFounderText()
    {
        Assert.Equal(
            "List the concrete facts only: title, purpose in one line, key numbers, dates, names, model numbers, " +
            "and any decisions or actions required. No generic statements. Answer in the document's language.",
            SummaryPolicy.DefaultPrompt);
    }

    [Fact]
    public void PromptBuilder_UsesDefault_AndIncludesDocumentLanguage()
    {
        var prompt = SummaryPolicy.BuildSystemPrompt(null, "", "Malay");
        Assert.StartsWith(SummaryPolicy.DefaultPrompt, prompt);
        Assert.Contains("Document language: Malay", prompt);
        Assert.Contains("Answer in Malay", prompt);
    }

    [Fact]
    public void PromptBuilder_UserOverrideWins_LanguageStillIncluded()
    {
        var prompt = SummaryPolicy.BuildSystemPrompt("Give me a haiku.", "settings text", "Japanese");
        Assert.StartsWith("Give me a haiku.", prompt);
        Assert.DoesNotContain(SummaryPolicy.DefaultPrompt, prompt);
        Assert.DoesNotContain("settings text", prompt);
        Assert.Contains("Document language: Japanese", prompt);
    }

    [Fact]
    public void PromptBuilder_SettingsPromptBeatsDefault_WhenNoUserOverride()
    {
        var prompt = SummaryPolicy.BuildSystemPrompt("  ", "settings text", "English");
        Assert.StartsWith("settings text", prompt);
    }

    [Fact]
    public void PromptBuilder_UnknownLanguage_SaysSoInsteadOfGuessing()
    {
        var prompt = SummaryPolicy.BuildSystemPrompt(null, null, SummaryPolicy.UnknownLanguage);
        Assert.Contains("not detected", prompt);
        Assert.Contains("language the excerpt is written in", prompt);
    }

    [Fact]
    public void PromptBuilder_LocalMemoryLine_OnlyWhenDigestPresent()
    {
        Assert.DoesNotContain("dual-brain", SummaryPolicy.BuildSystemPrompt(null, null, "English"));
        Assert.Contains("dual-brain", SummaryPolicy.BuildSystemPrompt(null, null, "English", hasLocalMemory: true));
    }

    [Theory]
    [InlineData("The quarterly report shows that revenue for the region is up and this is good for the team.", "English")]
    [InlineData("Laporan ini adalah untuk semua pekerja dan yang baru dengan maklumat dalam syarikat.", "Malay")]
    [InlineData("Der Bericht ist fertig und die Zahlen sind nicht schlecht für das Team.", "German")]
    [InlineData("本报告总结了第三季度的销售数据和主要决定。", "Chinese")]
    [InlineData("この報告書は第三四半期の売上をまとめたものです。", "Japanese")]
    [InlineData("이 보고서는 3분기 매출을 요약합니다.", "Korean")]
    [InlineData("Этот отчёт подводит итоги продаж за квартал.", "Russian")]
    [InlineData("รายงานนี้สรุปยอดขายไตรมาสที่สาม", "Thai")]
    public void DetectLanguage_KnownSamples(string text, string expected) =>
        Assert.Equal(expected, SummaryPolicy.DetectLanguage(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("SKU-4411 12.5 kg 2026-12-03 RM 1,200")]
    public void DetectLanguage_DoesNotGuess_OnTooLittleText(string? text) =>
        Assert.Equal(SummaryPolicy.UnknownLanguage, SummaryPolicy.DetectLanguage(text));

    [Fact]
    public void ShippedAppsettings_DoNotShadowTheNewDefaultPrompt()
    {
        // A non-blank Ai:SummaryPrompt in the repo file would silently replace the founder text for everyone.
        using var doc = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(ProjectRoot.Find(), "src", "NetieSpace", "appsettings.json")));
        var ai = doc.RootElement.GetProperty("Ai");
        var shipped = ai.TryGetProperty("SummaryPrompt", out var p) ? p.GetString() : null;
        Assert.True(string.IsNullOrWhiteSpace(shipped), $"appsettings.json Ai:SummaryPrompt must be blank, was: {shipped}");
    }
}

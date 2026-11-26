using System.Text.Json;
using PathHistory.Core;
using Xunit;

namespace PathHistory.Tests;

public sealed class ShortcutTests
{
    [Theory]
    [InlineData("SHIFT+WIN+V", ShortcutModifiers.Shift | ShortcutModifiers.Win, 0x56u, "Shift+Win+V")]
    [InlineData("ctrl + alt + p", ShortcutModifiers.Ctrl | ShortcutModifiers.Alt, 0x50u, "Ctrl+Alt+P")]
    [InlineData("Win+Ctrl+7", ShortcutModifiers.Win | ShortcutModifiers.Ctrl, 0x37u, "Ctrl+Win+7")]
    [InlineData("Windows+F5", ShortcutModifiers.Win, 0x74u, "Win+F5")]
    public void ParsesAndNormalizesGestures(string gesture, ShortcutModifiers modifiers, uint key, string normalized)
    {
        Assert.True(Shortcut.TryParse(gesture, out var shortcut, out _));
        Assert.Equal(new Shortcut(modifiers, key), shortcut);
        Assert.Equal(normalized, shortcut.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("V")]
    [InlineData("Shift+V")]
    [InlineData("Ctrl+Ctrl+V")]
    [InlineData("Hyper+V")]
    [InlineData("Ctrl+F12")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+Space")]
    public void RejectsUnusableGestures(string gesture) => Assert.False(Shortcut.TryParse(gesture, out _, out _));

    [Fact]
    public void ValidatesBothShortcutsTogether()
    {
        var settings = new Preferences().Validate();
        Assert.Equal("Ctrl+Alt+P", settings.Shortcut);
        Assert.Equal("Shift+Win+V", settings.PopupShortcut);
        Assert.Equal("", (settings with { PopupShortcut = "  " }).Validate().PopupShortcut);
        Assert.Equal("Shift+Win+V", (settings with { PopupShortcut = "win+shift+v" }).Validate().PopupShortcut);
        Assert.Throws<ArgumentException>(() => (settings with { PopupShortcut = "alt+ctrl+p" }).Validate());
        Assert.Throws<ArgumentException>(() => (settings with { Shortcut = "Shift+P" }).Validate());
    }

    [Fact]
    public void SettingsSavedBeforeThePopupExistedGainTheDefault()
    {
        var stored = """{"monitoring":true,"shortcut":"Ctrl\u002BAlt\u002BP","retentionDays":180}""";
        var settings = JsonSerializer.Deserialize<Preferences>(stored, new JsonSerializerOptions(JsonSerializerDefaults.Web))!.Validate();
        Assert.Equal("Shift+Win+V", settings.PopupShortcut);
    }
}

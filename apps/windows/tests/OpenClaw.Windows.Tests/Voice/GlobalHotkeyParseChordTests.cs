using FluentAssertions;
using OpenClaw.Node.Voice;

namespace OpenClaw.Windows.Tests.Voice;

public sealed class GlobalHotkeyParseChordTests
{
    // Modifier bit constants matching GlobalHotkeyPushToTalk internal MOD_* values.
    private const uint MOD_ALT = 0x1;
    private const uint MOD_CONTROL = 0x2;
    private const uint MOD_SHIFT = 0x4;

    // Virtual-key codes used by the parser fallback for modifier-only chords.
    private const uint VK_RMENU = 0xA5;
    private const uint VK_RCONTROL = 0xA3;
    private const uint VK_RSHIFT = 0xA1;

    [Fact]
    public void RAlt_ModifierOnly_ProducesRMenuVirtualKey()
    {
        var parsed = GlobalHotkeyPushToTalk.ParseChord("RAlt");
        parsed.VirtualKey.Should().Be(VK_RMENU);
        parsed.Modifiers.Should().Be(0, "a modifier-only chord folds into the virtual key");
    }

    [Fact]
    public void LCtrl_Space_ProducesControlModifierPlusSpace()
    {
        var parsed = GlobalHotkeyPushToTalk.ParseChord("LCtrl+Space");
        parsed.VirtualKey.Should().Be(0x20);
        parsed.Modifiers.Should().Be(MOD_CONTROL);
    }

    [Fact]
    public void CtrlShiftJ_ProducesCombinedModifiersPlusLetter()
    {
        var parsed = GlobalHotkeyPushToTalk.ParseChord("Ctrl+Shift+J");
        parsed.VirtualKey.Should().Be('J');
        parsed.Modifiers.Should().Be(MOD_CONTROL | MOD_SHIFT);
    }

    [Fact]
    public void NullChord_ProducesZeroes()
    {
        var parsed = GlobalHotkeyPushToTalk.ParseChord(null!);
        parsed.VirtualKey.Should().Be(0u);
        parsed.Modifiers.Should().Be(0u);
    }

    [Fact]
    public void Whitespace_IsTolerated()
    {
        var parsed = GlobalHotkeyPushToTalk.ParseChord("  Ctrl + Shift + K  ");
        parsed.VirtualKey.Should().Be('K');
        parsed.Modifiers.Should().Be(MOD_CONTROL | MOD_SHIFT);
    }
}

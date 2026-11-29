// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core.Tests;

public class AppIdentityTests
{
    [Fact]
    public void APackagedApplicationIsKnownByItsPackageFamilyName()
    {
        // Its windows belong to ApplicationFrameHost.exe, which is shared by every packaged application.
        Assert.Equal(
            "Microsoft.WindowsCalculator_8wekyb3d8bbwe",
            AppIdentity.Of("Microsoft.WindowsCalculator_8wekyb3d8bbwe", @"C:\Windows\System32\ApplicationFrameHost.exe"));
        Assert.Equal("Microsoft.WindowsTerminal_8wekyb3d8bbwe", AppIdentity.Of(" Microsoft.WindowsTerminal_8wekyb3d8bbwe ", null));
    }

    [Fact]
    public void AnyOtherApplicationIsKnownByItsLowercaseFileName()
    {
        Assert.Equal("code.exe", AppIdentity.Of(null, @"C:\Users\me\AppData\Local\Programs\Microsoft VS Code\Code.exe"));
        // An installer that keeps each version in its own folder does not change the id.
        Assert.Equal(
            AppIdentity.Of(null, @"C:\Users\me\AppData\Local\Discord\app-1.0.9001\Discord.exe"),
            AppIdentity.Of("", @"C:\Users\me\AppData\Local\Discord\app-1.0.9002\Discord.exe"));
        Assert.Equal("notepad.exe", AppIdentity.Of("   ", "NOTEPAD.EXE"));
    }

    [Fact]
    public void ForwardSlashesSeparateFoldersToo() =>
        Assert.Equal("firefox.exe", AppIdentity.Of(null, "C:/Program Files/Mozilla Firefox/Firefox.exe"));

    [Fact]
    public void NothingToNameTheProcessByGivesAnEmptyId()
    {
        Assert.Equal("", AppIdentity.Of(null, null));
        Assert.Equal("", AppIdentity.Of("", ""));
        Assert.Equal("", AppIdentity.Of(" ", "  "));
        // A path that ends in a separator names no file.
        Assert.Equal("", AppIdentity.Of(null, @"C:\Windows\"));
    }
}

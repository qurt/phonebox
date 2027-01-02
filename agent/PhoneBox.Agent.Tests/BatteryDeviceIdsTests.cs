using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using PhoneBox.Agent;
using Xunit;

public sealed class BatteryDeviceIdsTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("phonebox-battery-");
    private string KeyPath => Path.Combine(_directory.FullName, BatteryDeviceIds.FileName);
    private BatteryDeviceIds Start() => new(_directory.FullName);
    private static readonly DeviceBattery Mouse = new DeviceBattery("Mouse", 67, "mouse", false)
        .IdentifiedBy("bluetooth", "0123456789AB");

    public void Dispose() => _directory.Delete(recursive: true);

    [Fact]
    public void LampUpgradeKeepsOtherCardsAndMatchesTheVaderHeartbeat()
    {
        var lamp = new WidgetConfig { Id = "ha", Type = "ha", X = 6, Y = 2, W = 3, H = 2 };
        lamp.Set("items", new[] { new { id = "light.gostinaia_nastolnaia_lampa" } });
        var clock = new WidgetConfig { Id = "clock", Type = "clock" };
        var home = new PageConfig { Id = "home", Widgets = [clock, lamp] };
        var config = new AgentConfig { Pages = [home] };
        var store = new ConfigStore(Path.Combine(_directory.FullName, "config.json"));
        store.UpgradeHomePanel(config);
        store.UpgradeHomePanel(config);
        Assert.Same(clock, home.Widgets![0]);
        Assert.Equal("batteries", lamp.Type);
        Assert.Equal("single", lamp.Str("layout"));
        Assert.Equal(2, config.Pages.Count);
        var dash = Assert.Single(config.Pages[1].Widgets!);
        Assert.Equal("hadash", dash.Type);
        Assert.False(dash.Bool("kiosk"));

        var report = new byte[33];
        new byte[] { 0, 90, 165, 1, 1, 0, 130, 2 }.CopyTo(report, 0);
        report[12] = 0x14;
        var pad = Assert.IsType<DeviceBattery>(BatteryMonitor.ParseVader(report));
        Assert.Equal(80, pad.Level);
        Assert.True(pad.Charging);
        var id = lamp.Opt("device")!.Value.GetProperty("id").GetString();
        Assert.NotNull(id);
        Assert.Equal(id, Start().ForPanel(pad).Id);
        Assert.Null(BatteryMonitor.ParseVader([]));
        report[12] = 6;
        Assert.Null(BatteryMonitor.ParseVader(report));
        report[12] = 4;
        report[7] = 0;
        Assert.Null(BatteryMonitor.ParseVader(report));
    }

    [Fact]
    public void PanelReceivesOnlyTheKeyedIdAndItSurvivesRestart()
    {
        var first = Start().ForPanel(Mouse);
        var key = File.ReadAllBytes(KeyPath);
        Assert.Equal(32, key.Length);
        var expected = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes("bluetooth:0123456789AB"));
        Assert.Equal(Convert.ToHexStringLower(expected)[..32], first.Id);
        var restarted = Start();
        Assert.Equal(first.Id, restarted.ForPanel(Mouse with { Name = "Renamed", Level = 21 }).Id);
        Assert.NotEqual(first.Id, restarted.ForPanel(Mouse.IdentifiedBy("hidraw", "0123456789AB")).Id);
        Assert.NotEqual(first.Id, restarted.ForPanel(Mouse.IdentifiedBy("bluetooth", "0123456789AC")).Id);

        var json = JsonSerializer.Serialize(first, JsonSerializerOptions.Web);
        Assert.Contains($"\"id\":\"{first.Id}\"", json);
        Assert.DoesNotContain("0123456789AB", json);
        Assert.DoesNotContain("0123456789AB", JsonSerializer.Serialize(Mouse));
        Assert.DoesNotContain("0123456789AB", Mouse.ToString());

        var other = _directory.CreateSubdirectory("other");
        Assert.NotEqual(first.Id, new BatteryDeviceIds(other.FullName).ForPanel(Mouse).Id);
    }

    [Fact]
    public void NewKeyIsPrivateAndSharedByConcurrentStarts()
    {
        var ids = Enumerable.Range(0, 8).AsParallel().Select(_ => Start().ForPanel(Mouse).Id).ToArray();
        Assert.NotNull(ids[0]);
        Assert.All(ids, id => Assert.Equal(ids[0], id));
        var file = Assert.Single(_directory.GetFiles());
        Assert.Equal(KeyPath, file.FullName);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(KeyPath));
            return;
        }

        using var user = WindowsIdentity.GetCurrent();
        var acl = file.GetAccessControl();
        Assert.True(acl.AreAccessRulesProtected);
        Assert.Equal(user.User, acl.GetOwner(typeof(SecurityIdentifier)));
        var rule = Assert.Single(acl.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>());
        Assert.Equal(user.User, rule.IdentityReference);
        Assert.Equal(AccessControlType.Allow, rule.AccessControlType);
    }

    [Fact]
    public void StartsAtTheSameMomentNeverReplaceEachOthersKey()
    {
        // One round in a few hundred went wrong. Windows needs fewer to find its own gap, and longer for each.
        var rounds = OperatingSystem.IsWindows() ? 150 : 1500;
        for (var round = 0; round < rounds; round++)
        {
            var directory = _directory.CreateSubdirectory(round.ToString()).FullName;
            using var together = new Barrier(8);
            var ids = new string?[8];
            var starts = Enumerable.Range(0, 8).Select(i => new Thread(() =>
            {
                together.SignalAndWait();
                ids[i] = new BatteryDeviceIds(directory).ForPanel(Mouse).Id;
            })).ToList();
            starts.ForEach(t => t.Start());
            starts.ForEach(t => t.Join());
            Assert.NotNull(Assert.Single(ids.Distinct()));
        }
    }

    [Fact]
    public void AKeyThatAnotherProgramHoldsForAMomentIsReadAfterThat()
    {
        var id = Start().ForPanel(Mouse).Id;
        Assert.NotNull(id);
        var held = File.Open(KeyPath, FileMode.Open, FileAccess.Read, FileShare.None);
        var pauses = 0;
        Assert.Equal(id, new BatteryDeviceIds(_directory.FullName, () => { if (++pauses == 2) held.Dispose(); }).ForPanel(Mouse).Id);
        Assert.Equal(2, pauses);
    }

    [Fact]
    public void AKeyThatStaysHeldGivesNoIdAndADamagedOneIsNotTriedAgain()
    {
        Assert.NotNull(Start().ForPanel(Mouse).Id);
        var pauses = 0;
        using (File.Open(KeyPath, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Null(new BatteryDeviceIds(_directory.FullName, () => pauses++).ForPanel(Mouse).Id);
        Assert.Equal(5, pauses);
        using (var file = File.OpenWrite(KeyPath)) file.SetLength(1);
        Assert.Null(new BatteryDeviceIds(_directory.FullName, () => pauses++).ForPanel(Mouse).Id);
        Assert.Equal(5, pauses);
    }

    [Fact]
    public void AnonymousDevicesDoNotCreateAKeyAndDamagedKeysDoNotProduceIds()
    {
        Assert.Null(Start().ForPanel(new("Mouse", 67, "mouse", false)).Id);
        Assert.False(File.Exists(KeyPath));
        using (var file = AppPaths.CreateNewPrivate(KeyPath)) file.WriteByte(1);
        var reading = Start().ForPanel(Mouse);
        Assert.Null(reading.Id);
        Assert.Equal(67, reading.Level);
        Assert.Equal(1, new FileInfo(KeyPath).Length);
    }

    [Fact]
    public void AKeyReadableByOtherUsersIsRejected()
    {
        Assert.NotNull(Start().ForPanel(Mouse).Id);
        if (OperatingSystem.IsWindows())
        {
            var file = new FileInfo(KeyPath);
            var acl = file.GetAccessControl();
            acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null),
                FileSystemRights.Read, AccessControlType.Allow));
            file.SetAccessControl(acl);
        }
        else File.SetUnixFileMode(KeyPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead);
        Assert.Null(Start().ForPanel(Mouse).Id);
    }
}

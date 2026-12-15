using Kestrel.Core.Checks;

namespace Kestrel.Tests;

public class DeviceTests
{
    [Fact]
    public void Reading_this_pc_never_throws_and_hides_volumes()
    {
        var list = Devices.Read();
        Assert.DoesNotContain(list, d => d.Category is "Volume" or "VolumeSnapshot" && d.Failures == 0);
    }

    [Fact]
    public void Dropping_off_three_times_in_a_day_is_flapping_but_not_for_virtual_devices()
    {
        var now = DateTime.Now;
        List<DeviceEvent> ev = [new(now.AddHours(-1), "USB\\VID_1B1C&PID_0A51\\1", DeviceChange.Removed), new(now.AddHours(-2), "USB\\VID_1B1C&PID_0A51\\1", DeviceChange.Removed), new(now.AddHours(-3), "USB\\VID_1B1C&PID_0A51\\1", DeviceChange.Removed)];
        Assert.True(new DeviceSummary("USB:1B1C:0A51", "Receiver", "USB", false, ev).Flapping);
        Assert.False(new DeviceSummary("SWD\\Vpn", "VPN", "Net", true, ev).Flapping);
        Assert.False(new DeviceSummary("USB:1B1C:0A51", "Receiver", "USB", false, ev.Take(2).ToList()).Flapping);
    }
}

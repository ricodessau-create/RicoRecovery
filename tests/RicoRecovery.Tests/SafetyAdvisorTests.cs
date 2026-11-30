using RicoRecovery.Core.Models;
using RicoRecovery.Core.Safety;
using RicoRecovery.Tests.TestSupport;
using Xunit;

namespace RicoRecovery.Tests;

public sealed class SafetyAdvisorTests
{
    private static readonly IReadOnlySet<string> NoAcknowledgements = new HashSet<string>();

    [Fact]
    public void SystemDiskRequiresAcknowledgement()
    {
        var advisor = new SafetyAdvisor(new FakeDiskTopology { SystemDiskIndices = [0] });

        var report = advisor.EvaluateSource(Disk(0), true);

        Assert.Contains(report.Findings, finding => finding.Code == "SYSTEM_DISK" && finding.RequiresAcknowledgement);
        Assert.False(report.CanProceed(NoAcknowledgements));
        Assert.True(report.CanProceed(new HashSet<string> { "SYSTEM_DISK", "OTHER_WRITERS" }));
    }

    [Fact]
    public void OtherDiskHasNoSystemDiskFinding()
    {
        var advisor = new SafetyAdvisor(new FakeDiskTopology());

        var report = advisor.EvaluateSource(Disk(2), true);

        Assert.DoesNotContain(report.Findings, finding => finding.Code == "SYSTEM_DISK");
        Assert.False(report.IsBlocked);
    }

    [Fact]
    public void MissingAdministratorRightsAreReportedOnlyForPhysicalAccess()
    {
        var advisor = new SafetyAdvisor(new FakeDiskTopology { IsAdministrator = false });

        Assert.Contains(advisor.EvaluateSource(Disk(2), true).Findings, finding => finding.Code == "NOT_ADMIN");
        Assert.DoesNotContain(advisor.EvaluateSource(Disk(2), false).Findings, finding => finding.Code == "NOT_ADMIN");
    }

    [Fact]
    public void SolidStateDisksCarryTheTrimWarning()
    {
        var advisor = new SafetyAdvisor(new FakeDiskTopology());

        Assert.Contains(advisor.EvaluateSource(Disk(2, true), true).Findings, finding => finding.Code == "SSD_TRIM");
        Assert.DoesNotContain(advisor.EvaluateSource(Disk(2, false), true).Findings, finding => finding.Code == "SSD_TRIM");
        Assert.DoesNotContain(advisor.EvaluateSource(Disk(2, null), true).Findings, finding => finding.Code == "SSD_TRIM");
    }

    [Fact]
    public void DestinationOnTheSamePhysicalDiskIsBlocked()
    {
        var advisor = new SafetyAdvisor(new FakeDiskTopology { Resolver = _ => [2] });

        var report = advisor.EvaluateDestination(@"D:\Ziel", [2], null, 100);

        Assert.True(report.IsBlocked);
        Assert.Contains(report.Findings, finding => finding.Code == "SAME_DISK" && finding.Severity == SafetySeverity.Block);
    }

    [Fact]
    public void DestinationOnAnotherDiskIsAllowedWithoutFindings()
    {
        var advisor = new SafetyAdvisor(new FakeDiskTopology { Resolver = _ => [5] });

        var report = advisor.EvaluateDestination(@"D:\Ziel", [2], null, 100);

        Assert.False(report.IsBlocked);
        Assert.Empty(report.Findings);
    }

    [Fact]
    public void UnknownDestinationDiskNeedsAcknowledgement()
    {
        var advisor = new SafetyAdvisor(new FakeDiskTopology { Resolver = _ => [] });

        var report = advisor.EvaluateDestination(@"D:\Ziel", [2], null, 100);

        Assert.False(report.IsBlocked);
        Assert.False(report.CanProceed(NoAcknowledgements));
        Assert.True(report.CanProceed(new HashSet<string> { "DEST_UNKNOWN" }));
    }

    [Fact]
    public void InsufficientFreeSpaceIsBlocked()
    {
        var advisor = new SafetyAdvisor(new FakeDiskTopology { Free = 100 });

        var report = advisor.EvaluateDestination(@"D:\Ziel", [2], null, 500);

        var finding = Assert.Single(report.Findings);
        Assert.Equal("NO_SPACE", finding.Code);
        Assert.Contains("benötigt", finding.Message);
    }

    [Fact]
    public void BlankDestinationIsInvalid()
    {
        var report = new SafetyAdvisor(new FakeDiskTopology()).EvaluateDestination(" ", [2], null, 0);

        Assert.True(report.IsBlocked);
        Assert.Equal("DEST_INVALID", Assert.Single(report.Findings).Code);
    }

    [Fact]
    public void SameDriveLetterIsBlockedEvenWithoutTopologyInformation()
    {
        var advisor = new SafetyAdvisor(new FakeDiskTopology { Resolver = _ => [] });

        var report = advisor.EvaluateDestination(@"E:\Ziel", [], @"E:\", 100);

        Assert.True(report.IsBlocked);
        Assert.Contains(report.Findings, finding => finding.Code == "SAME_DRIVE");
    }

    [Fact]
    public void ReportsCanBeCombined()
    {
        var advisor = new SafetyAdvisor(new FakeDiskTopology());

        var combined = SafetyReport.Combine(
            advisor.EvaluateSource(Disk(0), true),
            advisor.EvaluateDestination(" ", [0], null, 0));

        Assert.True(combined.IsBlocked);
        Assert.Contains(combined.Findings, finding => finding.Code == "SYSTEM_DISK");
        Assert.Contains(combined.Findings, finding => finding.Code == "DEST_INVALID");
    }

    private static PhysicalDiskInfo Disk(int index, bool? solidState = false) =>
        new(index, "V", "M", "S", 1000, 512, DiskBusType.Usb, solidState, true);
}

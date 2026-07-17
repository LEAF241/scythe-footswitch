using ScytheFootswitch.Core;
using ScytheFootswitch.Core.Hid;
using ScytheFootswitch.Core.Protocol;
using ScytheFootswitch.Core.Services;

namespace ScytheFootswitch.Tests;

internal static class Program
{
    public static int Main()
    {
        var tests = new (string Name, Action Test)[]
        {
            ("Key map supported range", TestSupportedKeyRange),
            ("Decode keyboard", TestDecodeKeyboard),
            ("Decode mouse", TestDecodeMouse),
            ("Encode keyboard", TestEncodeKeyboard),
            ("Complete write sequence", TestWriteSequence),
            ("Reject partial write", TestRejectPartialWrite),
            ("Backup round trip", TestBackupRoundTrip),
        };

        var failures = 0;
        foreach (var (name, test) in tests)
        {
            try
            {
                test();
                Console.WriteLine($"PASS {name}");
            }
            catch (Exception ex)
            {
                failures++;
                Console.Error.WriteLine($"FAIL {name}: {ex.Message}");
            }
        }

        Console.WriteLine($"{tests.Length - failures}/{tests.Length} tests passed");
        return failures == 0 ? 0 : 1;
    }

    private static void TestSupportedKeyRange()
    {
        Equal((byte)0x45, KeyMap.Parse("f12"));
        Throws<ArgumentException>(() => KeyMap.Parse("f13"));
    }

    private static void TestDecodeKeyboard()
    {
        var assignment = ScytheProtocol.DecodeAssignment(
            1,
            [0x06, 0x01, 0x00, 0x16, 0x00, 0x00, 0x00, 0x00]);
        Equal(AssignmentKind.Keyboard, assignment.Kind);
        Equal((byte)0x01, assignment.ModifierMask);
        Equal((byte)0x16, assignment.KeyCodes.Single());
        Equal("ctrl+s", assignment.DisplayName);
    }

    private static void TestDecodeMouse()
    {
        var assignment = ScytheProtocol.DecodeAssignment(
            2,
            [0x06, 0x81, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00]);
        Equal(AssignmentKind.Mouse, assignment.Kind);
        Equal(
            MouseButton.Left,
            assignment.MouseButton ?? throw new InvalidOperationException("mouse button is null"));
    }

    private static void TestEncodeKeyboard()
    {
        var assignment = PedalAssignment.CreateKeyboard(1, 0x01, [0x16]);
        var reports = ScytheProtocol.EncodeAssignment(assignment);
        SequenceEqual([0x06, 0x01, 0x08, 0x01, 0x01, 0x00, 0x16, 0x00], reports[0]);
        SequenceEqual([0x06, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00], reports[1]);
    }

    private static void TestWriteSequence()
    {
        using var transport = new RecordingTransport();
        var protocol = new ScytheProtocol(transport, TimeSpan.Zero);
        protocol.WriteAssignments(
        [
            PedalAssignment.CreateKeyboard(1, 0x00, [0x2B]),
            PedalAssignment.CreateMouse(2, MouseButton.Right),
        ]);

        Equal(9, transport.Sent.Count);
        SequenceEqual([0x06, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00], transport.Sent[0]);
        SequenceEqual([0x06, 0x01, 0x08, 0x01, 0x00, 0x00, 0x2B, 0x00], transport.Sent[1]);
        SequenceEqual([0x06, 0x02, 0x08, 0x04, 0x82, 0x00, 0x00, 0x00], transport.Sent[3]);
        SequenceEqual([0x06, 0xAA, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00], transport.Sent[^1]);
    }

    private static void TestRejectPartialWrite()
    {
        using var transport = new RecordingTransport();
        var protocol = new ScytheProtocol(transport, TimeSpan.Zero);
        Throws<ArgumentException>(
            () => protocol.WriteAssignments(
                [PedalAssignment.CreateKeyboard(1, 0x00, [0x2B])]));
        Equal(0, transport.Sent.Count);
    }

    private static void TestBackupRoundTrip()
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            $"scythe-footswitch-test-{Guid.NewGuid():N}.json");
        try
        {
            var device = new HidDeviceInfo
            {
                Path = "test",
                VendorId = ScytheDeviceClient.VendorId,
                ProductId = ScytheDeviceClient.ProductId,
                VersionNumber = 0x0100,
                UsagePage = 0xFF00,
                Usage = 1,
                InputReportByteLength = 0,
                OutputReportByteLength = 0,
                FeatureReportByteLength = 8,
            };
            var assignments = new List<PedalAssignment>
            {
                PedalAssignment.CreateKeyboard(1, 0, [0x2B]),
                PedalAssignment.CreateKeyboard(2, 0, [0x28]),
            };

            _ = BackupStore.Save(path, device, assignments);
            var loaded = BackupStore.Load(path);
            Equal(2, loaded.Assignments.Count);
            Equal((byte)0x2B, loaded.Assignments[0].KeyCodes[0]);
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    private static void Equal<T>(T expected, T actual)
        where T : notnull
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"expected={expected}, actual={actual}");
        }
    }

    private static void SequenceEqual(byte[] expected, byte[] actual)
    {
        if (!expected.SequenceEqual(actual))
        {
            throw new InvalidOperationException(
                $"expected={Convert.ToHexString(expected)}, actual={Convert.ToHexString(actual)}");
        }
    }

    private static void Throws<T>(Action action)
        where T : Exception
    {
        try
        {
            action();
        }
        catch (T)
        {
            return;
        }

        throw new InvalidOperationException($"Expected {typeof(T).Name}");
    }

    private sealed class RecordingTransport : IFeatureTransport
    {
        public List<byte[]> Sent { get; } = [];

        public void SetFeature(byte[] report) => Sent.Add((byte[])report.Clone());

        public byte[] GetFeature(byte reportId, int reportLength) =>
            throw new NotSupportedException();

        public void Dispose()
        {
        }
    }
}

# Contributing

Contributions are welcome. This project targets one specific first-generation
device, so hardware observations should include the VID/PID, the interface
number, the current assignment, and the exact command or GUI action used.

## Development

1. Install the .NET 8 SDK on Windows 11.
2. Build with `dotnet build ScytheFootswitch.sln`.
3. Run protocol tests with:

   ```powershell
   dotnet run --project tests/Footswitch.Core.Tests -c Release
   ```

4. Confirm read-only device access before testing any write:

   ```powershell
   dotnet run --project src/Footswitch.Cli -- read
   ```

Never add real backup JSON files, USB serial numbers, or machine-specific HID
paths to a commit. Write tests for protocol changes before testing them on a
physical device.

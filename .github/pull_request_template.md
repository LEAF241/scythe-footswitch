## Summary

- 

## Validation

- [ ] `dotnet build ScytheFootswitch.sln -c Release`
- [ ] `dotnet run --project tests/Footswitch.Core.Tests -c Release`
- [ ] Read-only CLI check performed when HID code changed
- [ ] No real backup JSON, serial number, or machine-specific HID path added

## Hardware write

- [ ] No hardware write was required
- [ ] Hardware write was preceded by a backup and tested on `VID_0426&PID_3011`

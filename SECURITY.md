# Security policy

## Supported versions

Only the latest release is supported.

## Reporting a vulnerability

Please open a private security advisory on GitHub. Do not include personal
backup files or complete machine-specific HID paths in a public issue.

The application communicates only with `VID_0426&PID_3011`, uses the Windows
HID class driver, and does not install a kernel driver or background service.

# CM Core Mobile

A native Android companion to [CM Core for Windows](https://github.com/corbooo/cm-core), built for managing a workstation setup from a phone. CM Core communicates directly with devices on the local network; there is no cloud backend, user account service, or continuous background scanning.

## Features

| Device | Controls |
| --- | --- |
| Windows workstation | Wake-on-LAN, sleep, connection status, CPU/RAM/GPU/storage monitoring, authenticated SSH command console |
| OpenBench (Ubuntu) | Wake-on-LAN, shutdown, restart, media playback, hardware monitoring, authenticated SSH command console |
| Samsung TV | Wake, power toggle, volume adjustment, mute, navigation, input/source controls, channel controls and numeric keypad |
| Dashboard | Startup All, Shutdown All, device status, connection diagnostics and TV pairing recovery |

Shutdown All sleeps Windows, shuts down OpenBench and sends a power toggle to a reachable TV. Power requests are not guarantees of the device's final state. Refresh afterward to confirm and avoid repeating the TV toggle during a power transition.

Volume up/down changes the requested volume by one step. Applying a higher slider value over 5 requires confirmation.

## Technology and architecture

- C# and XAML, .NET 10 / .NET MAUI for Android
- SSH.NET for authenticated computer commands
- Wake-on-LAN over UDP for waking devices
- Samsung TV remote commands over a certificate-pinned WebSocket, with the TV's local UPnP HTTP endpoint for volume
- Android secure storage for the phone's SSH private key and TV authorization token

```text
CM Core Mobile
├── MainPage.xaml(.cs)  Dashboard and group power controls
├── Views/             Device pages, settings and SSH consoles
├── Components/        Shared UI and operation feedback
├── Services/          SSH, discovery, device commands and diagnostics
├── Models/            Device identity configuration and data models
├── ConfigExamples/    Public-safe templates for local device configuration
├── Platforms/Android/ Android lifecycle and network settings
└── Resources/         App icon, splash screen and images
```

Devices are discovered on demand and cached briefly. Computer identities are verified against their configured SSH host-key fingerprints; the TV's certificate fingerprint is also checked. Devices can be rediscovered as their IP addresses change within the configured subnet, provided the Android network policy allows any required local HTTP endpoints.

## Local configuration

The app requires device-specific configuration before a clean clone can be built and used. Actual device settings and the Android cleartext network policy are excluded from Git. Public examples are provided in `ConfigExamples/`.

From the repository root, copy the examples only if the local files do not already exist:

```powershell
if (-not (Test-Path "Models/DeviceSettings.cs")) {
    Copy-Item "ConfigExamples/DeviceSettings.cs.example" "Models/DeviceSettings.cs"
}
if (-not (Test-Path "Platforms/Android/Resources/xml/network_security_config.xml")) {
    Copy-Item "ConfigExamples/network_security_config.xml.example" "Platforms/Android/Resources/xml/network_security_config.xml"
}
```

Configure both local files before building:

| Local file | Configuration |
| --- | --- |
| `Models/DeviceSettings.cs` | Windows and Ubuntu SSH usernames, device MAC addresses, trusted SSH host-key fingerprints, LAN broadcast address, and trusted TV certificate fingerprint |
| `Platforms/Android/Resources/xml/network_security_config.xml` | Permit cleartext HTTP only for the local addresses required by the TV's UPnP volume endpoint |

Use the values from your own trusted devices, not the empty or documentation-only example values. Verify host and TV identities independently before entering or changing fingerprints. Keep the base cleartext policy disabled and replace the example IP address with the necessary local addresses. If a TV's address changes through DHCP, the network policy must permit its new address before local HTTP volume control will work.

Both local files must remain present on the development computer, but must not be committed. The example files are safe to track. Because device settings are compiled into the APK, distribute device-configured builds only to their intended users.

## Device setup

Use the following guidance to configure your own trusted LAN and devices. If hardware or network settings change, review the local configuration and rebuild when necessary.

### Windows

- OpenSSH Server enabled and reachable on the trusted LAN (TCP 22).
- A dedicated standard user account with public-key authentication.
- Confirm the authorized-keys file configured for that account and protect it with the appropriate permissions.
- Wake-on-LAN enabled on the wired network adapter and supported by the firmware.
- NVIDIA driver and `nvidia-smi` for optional GPU readings.

### OpenBench (Ubuntu)

- OpenSSH Server enabled and reachable on the trusted LAN (TCP 22).
- Authorized public keys in `~/.ssh/authorized_keys`.
- Wake-on-LAN enabled on the wired network adapter and supported by the firmware.
- `python3` for hardware readings, `playerctl` for media controls, and `nvidia-smi` if supported.
- Only the necessary `/usr/bin/systemctl poweroff` and `/usr/bin/systemctl reboot` commands are granted passwordless sudo access. Do not grant unrestricted passwordless sudo.

### Authorize a phone

Each app installation generates its own SSH key. Open **Settings > Share SSH public key**, send the entire public key to Windows and copy it to the clipboard. Never share the private key.

In an elevated PowerShell terminal, validate the copied key:

```powershell
$key = (Get-Clipboard -Raw).Trim()
if ($key -cnotmatch '^ssh-rsa [A-Za-z0-9+/=]+ cm-core-mobile$') {
    throw 'Copy the complete CM Core public key first.'
}
```

For the Windows OpenSSH configuration, enter the existing authorized-keys file path for the dedicated account and append the key if it is not already present. Stop if the configured file is missing; do not create a file with incorrect permissions.

```powershell
$file = Read-Host "Existing authorized-keys file path"
if (-not (Test-Path -LiteralPath $file -PathType Leaf)) {
    throw 'Check the existing OpenSSH AuthorizedKeysFile setting.'
}
$line = "restrict $key"
if (-not (Get-Content -LiteralPath $file | Where-Object { $_ -ceq $line })) {
    Add-Content -LiteralPath $file -Encoding ascii -Value $line
}
```

For the Ubuntu setup, append the key once using your existing SSH alias from Windows:

```powershell
$ubuntuHost = Read-Host "Ubuntu SSH alias"
"restrict $key" | ssh $ubuntuHost 'tr -d \\r >> ~/.ssh/authorized_keys; chmod 600 ~/.ssh/authorized_keys'
```

This assumes the Windows-to-OpenBench SSH connection and Ubuntu authorization file already exist. For a newly configured Ubuntu host, create the user's `~/.ssh` directory with mode 700 first and use the appropriate SSH alias.

Repeat for each phone. If a phone is retired or the app is reinstalled, remove only that installation's obsolete public key from both computers; preserve other trusted keys. Back up the authorization files before editing, verify the remaining connections, then discard the temporary backups.

### Samsung TV

Turn on the TV, open its remote page and send a remote command. Approve the request on the TV. If the saved token becomes invalid, use **Settings > Reset TV pairing**, then approve again. This does not revoke TV-side permissions; remove obsolete connections in the TV's device settings if needed.

Use **Settings > Run diagnostics** to verify the phone's SSH identity, TV pairing and device connections.

## Development

### Prerequisites (Windows)

- .NET 10 SDK with the Android MAUI workload
- Android SDK and platform tools at `%LOCALAPPDATA%\Android\Sdk`
- Java SDK at `%LOCALAPPDATA%\Android\Jdk`
- Physical Android device with USB debugging enabled

After configuring the two local files, build from the repository root:

```powershell
dotnet build -f net10.0-android `
    "-p:AndroidSdkDirectory=$env:LOCALAPPDATA\Android\Sdk" `
    "-p:JavaSdkDirectory=$env:LOCALAPPDATA\Android\Jdk"
```

To build and deploy a debug version to an intended test device:

```powershell
dotnet build -t:Run -f net10.0-android `
    "-p:AndroidSdkDirectory=$env:LOCALAPPDATA\Android\Sdk" `
    "-p:JavaSdkDirectory=$env:LOCALAPPDATA\Android\Jdk"
```

Check dependencies for published vulnerability advisories:

```powershell
dotnet package list --vulnerable --include-transitive
```

Use a separate development/test device when possible. Debug and release builds use different signatures. Switching a phone between them may require a one-time uninstall and authorization setup. Uninstalling or clearing app data removes its saved credentials.

## Signed releases

The permanent release keystore is stored outside the repository:

```text
$env:LOCALAPPDATA\CMCore\Signing\cmcore.keystore
```

Keep it and its password backed up securely. Do not commit them, generate a replacement for regular updates, or distribute the private signing key.

Build a signed release APK with:

```powershell
.\publish.ps1
```

Enter the existing keystore password when prompted. The script checks the project and toolchain paths, publishes an APK in Release configuration, and clears the temporary password environment variable when it finishes. It does not create a key, change the version, install an application, or commit anything.

The output is:

```text
bin\Release\net10.0-android\publish\com.corbinm.cmcore-Signed.apk
```

If the SDK or keystore is located elsewhere, override the script parameters:

```powershell
.\publish.ps1 -KeyStore 'D:\Secure\cmcore.keystore' -AndroidSdkDirectory 'D:\Android\Sdk' -JavaSdkDirectory 'D:\Android\Jdk'
```

### Update workflow

1. Develop and test changes using an intended test device.
2. Update `ApplicationDisplayVersion` and increment `ApplicationVersion` in `CMCore.Mobile.csproj`.
3. Run the dependency check and `publish.ps1`.
4. Test the signed release, then install it over the existing release on the intended device.
5. Commit the tested code and create a version tag when it is ready.

Example: v1.0.0 uses build 2; v1.0.1 would use build 3. Keep the application ID `com.corbinm.cmcore` and original release signing key. These allow normal updates to retain existing app data, SSH authorization and TV pairing.

To install or update a release, connect only the intended device:

```powershell
$adb = "$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe"
& $adb devices
& $adb install -r ".\bin\Release\net10.0-android\publish\com.corbinm.cmcore-Signed.apk"
```

If installation reports a signature mismatch, stop and check the signing identity and installed build. Do not uninstall a working release just to fix an update.

## Security and limitations

- Intended for a trusted local network only. Do not expose SSH or TV control ports to the public internet.
- The network check uses Wi-Fi and the configured subnet, not a cryptographic Wi-Fi identity.
- SSH consoles require device authentication and lock when the app is backgrounded. SSH private keys are stored in Android secure storage; command execution is not an interactive terminal session.
- Use the least-privileged computer accounts and keep their SSH host keys pinned. Do not automatically trust new fingerprints.
- TV volume uses the local, unencrypted UPnP endpoint. TV reachability is not proof that the television is displaying an image.
- Wake and power commands are best-effort; no background monitoring or guaranteed delivery.
- Phone keys, TV tokens, host credentials and release-signing credentials must never be committed to source control.
- Keep the real device configuration files local; use the public examples when sharing the project.

## Status

Version 1.0.0 is the initial stable personal release. Future changes are driven by actual day-to-day needs rather than feature count.

## References

- [Android network security configuration](https://developer.android.com/privacy-and-security/security-config)
- [.NET MAUI Android command-line publishing](https://learn.microsoft.com/en-us/dotnet/maui/android/deployment/publish-cli?view=net-maui-10.0)
- [Android app updates and signing identity](https://developer.android.com/google/play/app-updates)
- [Windows OpenSSH key management](https://learn.microsoft.com/en-us/windows-server/administration/openssh/openssh_keymanagement)

# Installation and build

## Install or remove LotSizing

Run the Windows x64 Setup from the GitHub release. The Setup requires administrator approval, adds LotSizing to the Start menu and registers its uninstaller in Windows Settings. The Setup is unsigned. Compare the downloaded file with the release checksum before running it.

```powershell
Get-FileHash .\LotSizing-Setup-x64.exe -Algorithm SHA256
```

## Build

Use Windows x64 and the .NET SDK declared in global.json. Clone with submodules, or run git submodule update --init --recursive in an existing checkout. Build and test as shown in the README. To run a framework-dependent build, install the x64 Windows App Runtime 2.7 and WebView2 Runtime.

## Rebuild the offline Setup

1. Publish LotSizing.Desktop with the command below.
2. Copy the application XBF files and LotSizing.Desktop.pri from the corresponding build output into the publish directory if the SDK omits them from the published output.
3. Put the Microsoft x64 [Visual C++ redistributable](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist) and [WebView2 Evergreen Standalone Installer](https://developer.microsoft.com/en-us/microsoft-edge/webview2/#download) into one directory as vc-redist.exe and webview2.exe. Check their Authenticode signatures.
4. Compile installer/LotSizing.iss with Inno Setup 6.7.4. Pass the absolute payload and redistributable directories as /DPayload and /DRedist respectively. Use /O to select the output directory.

```powershell
dotnet publish LotSizing.Desktop/LotSizing.Desktop.csproj -c Release -r win-x64 --self-contained true -p:WindowsAppSDKSelfContained=true -p:Platform=x64 -o artifacts/payload
```

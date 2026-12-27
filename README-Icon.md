# TaxBenefit Tracker v1.0.0 — approved navy app icon

This package contains only new icon assets and integration instructions. It does not replace the existing project, settings, or database.

## 1. Copy the three icon files

Copy the three files from the included Assets folder **into** the existing TaxBenefitTracker/Assets directory. Do not replace the entire Assets directory.

- AppIcon.png: 1024 × 1024 RGBA master image
- AppIcon.icns: multi-resolution icon for macOS bundles
- AppIcon.ico: multi-resolution icon for Windows, 16–256 pixels

## 2. Set the Avalonia window icon

In Views/MainWindow.axaml, find the opening Window element and insert the Icon attribute next to its existing Title attribute:

```xml
Title="TaxBenefit Tracker"
Icon="/Assets/AppIcon.ico"
```

Keep the other attributes unchanged. The existing project already includes Assets/** as Avalonia resources.

## 3. Embed the Windows executable icon

In TaxBenefitTracker.csproj, add the following line inside the first PropertyGroup:

```xml
<ApplicationIcon>Assets/AppIcon.ico</ApplicationIcon>
```

Do not replace the project file or change its .NET version or package dependencies.

## 4. Build and verify

From the original project folder:

```bash
dotnet build
dotnet run -- --test
dotnet run
```

## 5. Add the macOS Dock/Finder icon during publishing

The Avalonia window icon does not control the macOS Dock icon. After creating the .app bundle as described earlier, run from the source project folder:

```bash
APP="$HOME/Desktop/TaxBenefit Tracker.app"
mkdir -p "$APP/Contents/Resources"
cp Assets/AppIcon.icns "$APP/Contents/Resources/AppIcon.icns"
```

In the app bundle's Contents/Info.plist, put the following key and value inside the existing dict, before its closing tag:

```xml
<key>CFBundleIconFile</key>
<string>AppIcon.icns</string>
```

Then validate and open the bundle:

```bash
plutil -lint "$APP/Contents/Info.plist"
open "$APP"
```

Install the finished bundle in Applications after checking that it opens. For Windows, publish after the project changes and transfer the entire publish folder.

## References

- https://docs.avaloniaui.net/docs/how-to/window-how-to
- https://docs.avaloniaui.net/docs/deployment/macos/
- https://learn.microsoft.com/en-us/visualstudio/msbuild/common-msbuild-project-properties

The icon files were decoded successfully and checked for transparency. Actual app compilation and desktop display should be verified on your Mac and Windows computer.

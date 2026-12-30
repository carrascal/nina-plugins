using System.Reflection;
using System.Runtime.InteropServices;

// Metadades que N.I.N.A. llegeix per mostrar el plugin al Plugin Manager.
[assembly: Guid("14bd24fc-67c5-4b23-a027-a6f9f40e8180")]
[assembly: AssemblyTitle("ImageInsight")]
[assembly: AssemblyDescription("Live quality chart of the session: spot bad frames and remove them directly from the chart")]
[assembly: AssemblyCompany("David CR")]
[assembly: AssemblyProduct("ImageInsight")]
[assembly: AssemblyCopyright("Copyright © 2026 David CR")]
[assembly: AssemblyVersion("0.1.12.0")]
[assembly: AssemblyFileVersion("0.1.12.0")]

[assembly: AssemblyMetadata("MinimumApplicationVersion", "3.2.0.2001")]
[assembly: AssemblyMetadata("License", "MPL-2.0")]
[assembly: AssemblyMetadata("LicenseURL", "https://www.mozilla.org/en-US/MPL/2.0/")]
[assembly: AssemblyMetadata("Repository", "https://github.com/carrascal/nina-plugins")]
[assembly: AssemblyMetadata("Homepage", "https://github.com/carrascal/nina-plugins")]
[assembly: AssemblyMetadata("Tags", "Image,Quality,HFR,Statistics")]
[assembly: AssemblyMetadata("ChangelogURL", "")]
[assembly: AssemblyMetadata("FeaturedImageURL", "")]
[assembly: AssemblyMetadata("ScreenshotURL", "")]
[assembly: AssemblyMetadata("AltScreenshotURL", "")]
[assembly: AssemblyMetadata("LongDescription", @"ImageInsight adds a panel to the Imaging tab that shows the quality of every frame as it is saved, like HFR History, and lets you remove the bad ones directly from the chart.

## Getting started

1. In the **Imaging** tab, open the ImageInsight panel from the panel buttons at the top and dock it wherever you like.
2. Start imaging. Each saved LIGHT or SNAPSHOT frame adds a point: HFR on the left axis, stars on the right axis. A triangle marks an autofocus run.

## Using the chart

- **Click** a frame to select it. Click again to deselect it.
- **Double-click** a point to move the file to the rejected folder. It does not ask for confirmation.
- **Right-click** a frame and choose **Show info** to see all its metrics. The same menu lets you disable it, move it, delete it or open its folder.
- **Mouse wheel** to zoom in on a stretch of frames, then drag sideways to move along. Zoom all the way out to see the whole session.

## Rejection filters

Open them with the **Filters** button. Filters only mark frames in red: no file is touched until you press **Run rejection** and confirm.

- **%** marks the worst X % of the frames compared with the average of the session or with a moving average. By default, the worst 5 % of HFR and stars.
- **<** and **>** keep the frames below or above a fixed threshold, which you can type or drag in the chart. **auto** sets it to the median ± 2σ.

Only comparable frames are compared: same image type, filter, exposure time, gain, offset, binning and star detector.

Choose how the filters start in every session in **Options**, above.

## Files

Rejected frames are moved to a *_rejected* folder next to the originals. Deleted frames go to the Windows Recycle Bin. Every action is logged in *%LOCALAPPDATA%\NINA\ImageInsight\actions.log*.

## FWHM and eccentricity

In N.I.N.A. 3.2 these metrics need the Hocus Focus star detector with PSF fitting enabled, and the pixel size and focal length set in N.I.N.A.")]
[assembly: ComVisible(false)]

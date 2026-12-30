# ImageInsight for N.I.N.A.

ImageInsight adds a panel to the Imaging tab of [N.I.N.A.](https://nighttime-imaging.eu/) that shows the quality of every frame of the session as it is saved, like HFR History, and lets you get rid of the bad ones directly from the chart.

![ImageInsight panel](docs/panel.png)

*HFR on the left axis, stars on the right axis, autofocus runs as triangles. The frames in red are the worst 5 % of each metric.*

## Requirements

- N.I.N.A. 3.2 (64-bit). N.I.N.A. 3.3 has not been tested.
- Star detection has to be active, otherwise there is no HFR or star count to show.
- FWHM and eccentricity are optional. In N.I.N.A. 3.2 they need the [Hocus Focus](https://github.com/ghilios/joko.nina.plugins) star detector with PSF fitting enabled, and the camera pixel size and telescope focal length set in N.I.N.A.

## Installation

1. In N.I.N.A., go to **Options > General > Plugin Repositories**, press **+** and enter this address:

   ```
   https://raw.githubusercontent.com/carrascal/nina-plugins/main
   ```

2. Open the **Plugins** tab, find ImageInsight among the available plugins and install it.
3. Restart N.I.N.A.
4. In the **Imaging** tab, open the ImageInsight panel from the panel buttons at the top and dock it wherever you like.

New versions appear in the **Plugins** tab, where you can install the update.

To install it by hand instead, close N.I.N.A., download the zip from [Releases](https://github.com/carrascal/nina-plugins/releases) and unzip its files into `%LOCALAPPDATA%\NINA\Plugins\3.0.0\ImageInsight`. To update, replace all the files.

## The chart

Each saved LIGHT or SNAPSHOT frame adds a point. Flats, darks and bias frames are ignored.

- The first metric (HFR by default) uses the left axis and the second one (stars by default) the right axis. The scales leave room so that the two lines do not overlap in normal conditions.
- The scale follows the typical values of the session, so a single very bad frame does not flatten the rest. A value beyond the scale is drawn at the edge with a larger dot.
- The zoom is kept when new frames arrive. If the last frame was in view, the chart keeps following the new ones.
- A triangle at the bottom marks an autofocus run, placed between the frames before and after it.
- Coloured bands show the filter used for each frame.
- Frames that would be rejected have a red dot and a red band.

| Action | Result |
| --- | --- |
| Click a frame | Select it. Click again, or outside the plot, to deselect |
| Double-click a point | Move the file to the rejected folder, **without asking** |
| Right-click a frame | Menu: show info (all its metrics), disable, move to the rejected folder, delete, open folder |
| Drag a dashed threshold line | Change a fixed threshold |
| Mouse wheel | Zoom in or out around the pointer (bar and line charts). Zoom all the way out to see the whole session |
| Drag sideways while zoomed in | Move along the session |

**Disable** leaves the file alone and only excludes the frame from the statistics.

## Rejection filters

Open them with the **Filters** button or the gear icon in the panel header. Filters only *mark* frames. No file is touched until you press **Run rejection…** and confirm.

There are two filters, one for each metric in the chart. By default both are enabled and mark the worst 5 % of HFR and stars. Tick or untick the box to enable or disable a filter, and choose how it works:

- **%** (default): marks the worst X % of the frames compared with the average. Only the bad side counts: high HFR, or few stars. The average leaves out the most extreme values, and there are two kinds, which you choose in the plugin options:
  - **Session average** (default): the average of all the comparable frames of the session.
  - **Moving average**: each frame is compared with the 5 frames before it, itself and the 5 after it. A slow drift through the night does not count, but a sudden jump caused by wind or a cloud does.
- **<** or **>**: keeps the frames below or above a fixed threshold. **auto** sets the threshold to the median ± 2σ of the group and updates it with every new frame.

About the percentage:

- It always marks something, even on a perfect night. Check the chart before running the rejection.
- Frames that were already removed or disabled count towards the percentage, so running the rejection twice does not eat into the good frames.
- With 5 %, nothing is marked until a group has 10 frames.
- If both filters are enabled, each one marks its own percentage.

### Groups

Only comparable frames are compared. Frames are grouped by image type, filter, exposure time, gain, offset, binning and star detector, and the limits are calculated for each group. **All frames** shows the whole session in one chart; untick it to see a single group.

## What happens to the files

- **Move to the rejected folder**: the file goes to a `_rejected` folder next to the original (`_descartats` or `_descartadas` if N.I.N.A. is in Catalan or Spanish). To recover it, move it back by hand.
- **Delete**: the file goes to the Windows Recycle Bin, after a confirmation.

Every action is logged in `%LOCALAPPDATA%\NINA\ImageInsight\actions.log`.

The panel keeps the current session only. It starts empty when N.I.N.A. starts.

## Options

In **Plugins > Installed > ImageInsight**:

- **Show the Advanced mode button** (off by default): adds a button to the panel that switches to a larger view with six configurable charts (bars, line, scatter or radar), a table of groups, the list of frames and a filter for every metric: HFR, FWHM, eccentricity, stars, median, MAD, mean, guiding RMS, HFR standard deviation and sensor temperature.

![Advanced mode](docs/advanced.png)

- **Default filters**: how the two basic filters start in every session. For each one you choose whether it is enabled, the metric, how it works (**%**, **<** or **>**) and the value. Leave the value of a **<** or **>** filter empty for an automatic threshold. A change here is applied to the current session at once, replacing what is set in the panel.
- **Compare % with**: the session average or the moving average.

## Building from source

You need the .NET 8 SDK or later and N.I.N.A. 3.2 installed in its default folder; the project references the DLLs of that installation. The code comments are in Catalan.

```powershell
dotnet build src\ImageInsight\ImageInsight.csproj
```

The build copies the plugin to the N.I.N.A. plugin folder, so N.I.N.A. must be closed. Add `-p:DeployToNina=false` to build without copying.

```powershell
dotnet run --project tests\ImageInsight.Core.Tests
```

## Use of AI

The code and documentation of this plugin were written with extensive help from an AI assistant, Claude (Anthropic). David CR directed the work and maintains the plugin.

## License

Copyright © 2026 David CR. [Mozilla Public License 2.0](LICENSE)

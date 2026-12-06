<a name="readme-top"></a>

<p align="center"> <img alt="Saku Overclock" src="https://raw.githubusercontent.com/Erruar/Saku-Overclock/refs/heads/master/Saku%20Overclock/Assets/StoreLogo.png" width="140"> </p> <h1 align="center">Saku Overclock</h1> <p align="center"><b>Hardware optimization and fine-tuning for AMD</b><br>Access hidden power, current and thermal parameters on your device, with smart suggestions.</p> <p align="center"> <img src="https://img.shields.io/badge/license-GPL--3.0-blue" alt="License GPL-3.0"> <img src="https://img.shields.io/badge/platform-Windows-0078D6?logo=windows" alt="Windows"> <a href="https://www.dmca.com/r/0l8wx4k"><img src="https://img.shields.io/badge/DMCA-protected-blue" alt="DMCA protected"></a> <a href="https://discord.com/invite/eFcP6TSjEZ"><img src="https://img.shields.io/badge/Join%20our-discord-%23ff7f50?style=flat&logo=discord&logoColor=%23ff7f50" alt="Discord"></a> </p> <p align="center"> <a href="https://github.com/Erruar/Saku-Overclock/releases">Download</a> · <a href="#features">Features</a> · <a href="#supported-hardware">Supported hardware</a> · <a href="#ui-design-overview">UI overview</a> · <a href="https://github.com/Erruar/Saku-Overclock/wiki/FAQ">Docs</a> · <a href="https://discord.com/invite/eFcP6TSjEZ">Community</a> </p>

---

<p align="center"> <a href="https://github.com/Erruar/Saku-Overclock/blob/master/Images/main/main.png"> <img src="https://raw.githubusercontent.com/Erruar/Saku-Overclock/refs/heads/master/Images/main/main.png" alt="Saku Overclock main window" width="800"> </a> </p>

## What it does

On many systems classic overclocking is locked by vendor. Saku Overclock works with what is still open: power limits, currents, thermal limits, voltages and other hidden parameters. By optimizing them it can often raise real operating frequencies, up to the maximum your silicon allows, while improving efficiency and temperatures. Pick a preset and press Apply, or open detailed settings and tune everything yourself

Trusted by 7400+ of users worldwide

## Features

- **Fine-tuning**: power and thermal limits, VRM currents, SoC and iGPU parameters, P-States, all-core and per-core Curve Optimizer. Only options your hardware supports are shown, with suggested values.
- **Presets**: premade presets (Smart Mode, Performance) and custom ones built with simple sliders. Switch instantly with hotkeys: `CTRL + ALT + W` for custom presets, `CTRL + ALT + P` for premade ones.
- **Monitoring**: per-core CPU data, VRM, iGPU and Nvidia dGPU, RAM timings, battery health. Available as a dashboard, a tray monitor (TrayMon) and an in-game RTSS overlay.
- **Auto-apply at boot**: settings are applied before you sign in, with crash protection ([SafeGuards](#safeguards)).
- **Notification Center**: shows which settings were applied, which were not, and why. Logs persist across restarts.
- **Reapply option**: re-applies your values every few seconds if BIOS or vendor software resets them.
- **Special fixes**: includes a fix for common Ryzen 0.4 GHz frequency issue. Can return back normal speed.
- **Tools for experts**: Smart diagnostic and PowerMon Pro, a built-in PM Table viewer for debugging.
- **Customization**: themes, custom backgrounds including GIFs, editable overlay layout, customizable traymon icons, sharing user presets.

## Supported hardware

Saku Overclock runs on a wide range of AMD-based devices:

- Laptops and desktop PCs
- Mini PCs and all-in-ones
- Handhelds
- Passive (fanless) and embedded systems

Supported processors range from **Carrizo** (A-Series 6th gen, for example A10-8700P) to current **Ryzen**. Some features depend on the processor generation, and the app shows only what your hardware supports. See more ![here](https://github.com/Erruar/Saku-Overclock/wiki/Supported%E2%80%90Models)

## Architecture

Saku Overclock is a system of three components that talk to each other, not a single monolithic app.

|Component|Role|
|---|---|
|**Service**|Runs as a system service. Applies presets, handles hotkeys, drives TrayMon and RTSS overlays. Native AOT.|
|**Client**|WinUI 3 interface for configuring and monitoring. Only needed when you want to change something.|
|**Overlay**|In-game and tray overlays. Native AOT.|

- **Nothing needs to stay open.** Presets, hotkeys, TrayMon and RTSS overlays work without client running, using almost no resources. If you want client at login, you can enable its autostart.
- **Early application.** With auto-apply enabled, service applies your settings while Windows logo is still spinning on the black screen.
- **Trust chain.** Service runs as SYSTEM, every component is signed with a project trusted certificate, and the signature is verified before the components connect to each other.

### SafeGuards

If previous session ended in a crash (blue screen), service does not apply your settings on the next boot. Device starts with factory values and you get a notification explaining why. Open the app, lower values, and try again.

## Get started

1. Download the installer from [Releases page](https://github.com/Erruar/Saku-Overclock/releases).
2. Install and launch. A first-run screen helps you set things up.
3. Choose a preset on the main dashboard and press **Apply**.
4. In **Settings**, enable **Startup with OS** and **Auto-apply latest settings** to make it permanent.

App may ask to install **PawnIO** driver on first launch. It is required for hardware access, please allow it.

## Tuning safely

- **Change values in small steps.** Add a little (for example +5 W), apply, test under load, repeat.
- **Check Notification Center** after applying.
- **If the device freezes**, hold power button for 5-10 seconds. That is normal during tuning. Thanks to SafeGuards next boot uses factory settings, so lower your values and try again.

## UI Design Overview

<p align="center"> <img src="https://raw.githubusercontent.com/Erruar/Saku-Overclock/refs/heads/master/Images/main/overbiew.webp" alt="Saku Overclock UI design overview" width="100%"> </p>

## Roadmap

- [ ] **Nvidia GPU tuning**, including automatic undervolting and hidden parameters of laptop GPUs
- [ ] **Expanded functionality for desktop PCs**
- [ ] **More adaptive features**
- [ ] **Smoother experience** with RTSS overlay and TrayMon icons

Development after 1.0 release is driven by community feedback and polls. See [open issues](https://github.com/Erruar/Saku-Overclock/issues) for proposed features and known problems.

## Built with

C#, WinUI 3 and Windows App SDK. Service and overlay are compiled with Native AOT.

- [ZenStates-Core](https://github.com/irusanov/ZenStates-Core): SMU communication
- [PawnIO](https://pawnio.eu/): low-level driver for hardware access
- inpoutx64: direct memory access
- [Saku RTSS CLI](https://github.com/Erruar/RTSS-CLI): a custom C++ bridge for in-game overlay
- [Collapse Launcher UI Elements](https://github.com/CollapseLauncher/Collapse): UI/UX components adapted under the MIT License, attributed in source files

## Contributing

Fork the repo, create a feature branch, and open a pull request. You can also open an issue with `enhancement` tag.

1. [Fork](https://github.com/Erruar/Saku-Overclock/fork) the project
2. `git checkout -b feature/AmazingFeature`
3. `git commit -m 'Add some AmazingFeature'`
4. `git push origin feature/AmazingFeature`
5. [Open a pull request](https://github.com/Erruar/Saku-Overclock/pulls)

Found a bug? [Report an issue](https://github.com/Erruar/Saku-Overclock/issues/new).

## License

[![FOSSA Status](https://app.fossa.com/api/projects/git%2Bgithub.com%2FErruar%2FSaku-Overclock.svg?type=shield)](https://app.fossa.com/projects/git%2Bgithub.com%2FErruar%2FSaku-Overclock?ref=badge_shield)

Free and open-source software under the **GPL-v3.0**. See LICENSE.md.

### Distribution

You are welcome to distribute Saku Overclock on software portals and tech blogs. Please:

1. Credit **Serzhik Sakurajima (Erruar)** as the creator.
2. Write original reviews instead of copying this README.
3. Link to [GitHub repository](https://github.com/Erruar/Saku-Overclock) and [Discord community](https://discord.com/invite/eFcP6TSjEZ).

## Contact

- Community and support: [Discord](https://discord.com/invite/eFcP6TSjEZ)
- Email: erruarbrorder@gmail.com

<p align="right"><a href="#readme-top">back to top</a></p>

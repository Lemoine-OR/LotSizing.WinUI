<p align="center">
  <img src="docs/assets/lotsizing.png" alt="LotSizing" width="104">
</p>

<h1 align="center">LotSizing WinUI</h1>

<p align="center">
  <strong>A Windows workbench for building and validating lot-sizing instances.</strong>
</p>

<p align="center">
  <a href="https://github.com/Lemoine-OR/LotSizing.WinUI/actions/workflows/build.yml"><img src="https://github.com/Lemoine-OR/LotSizing.WinUI/actions/workflows/build.yml/badge.svg?branch=main" alt="Build and Test"></a>
  <a href="https://github.com/Lemoine-OR/LotSizing.WinUI/releases/latest"><img src="https://img.shields.io/github/v/release/Lemoine-OR/LotSizing.WinUI?label=release" alt="Latest release"></a>
  <img src="https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&amp;logoColor=white" alt=".NET 10">
  <img src="https://img.shields.io/badge/C%23-239120?logo=csharp&amp;logoColor=white" alt="C#">
</p>

<p align="center">
  <a href="https://github.com/Lemoine-OR/LotSizing.WinUI/releases/latest/download/LotSizing-Setup-x64.exe"><img src="https://img.shields.io/badge/DOWNLOAD-Windows%20x64%20Setup-2EA44F?style=for-the-badge&amp;logo=github&amp;logoColor=white" alt="Download Windows Setup"></a>
  <a href="https://github.com/Lemoine-OR/LotSizing.WinUI/releases/latest/download/LotSizing-Setup-x86.exe"><img src="https://img.shields.io/badge/DOWNLOAD-Windows%20x86%20Setup-2EA44F?style=for-the-badge&amp;logo=github&amp;logoColor=white" alt="Download Windows 32-bit Setup"></a>
  <a href="docs/installation.md"><img src="https://img.shields.io/badge/DOCUMENTATION-Installation%20and%20build-0969DA?style=for-the-badge&amp;logo=readthedocs&amp;logoColor=white" alt="Installation and build documentation"></a>
</p>

<p align="center">
  <a href="https://github.com/Lemoine-OR/LotSizing.WinUI/releases">All releases</a> ·
  <a href="https://github.com/Lemoine-OR/LotSizingDataModel">Data model</a> ·
  <a href="https://github.com/Lemoine-OR/LotSizing.WinUI/issues">Issues</a>
</p>

<p align="center">
  <img src="docs/assets/model-workspace.png" alt="The LotSizing WinUI model workspace with a multi-site demonstration instance" width="900">
</p>

---

## Overview

**LotSizing WinUI** is the desktop companion to LotSizingDataModel. Create an instance from guided forms, or import an XML instance and edit a working copy. Browse the logistics network, enter period-based quantities and capacities, and follow validation diagnostics to the relevant field. The interface is available in French, English, German and Italian.

- Edit items, bills of materials, demand, plants, work centres, stock, transport, purchasing and objectives.
- Inspect and edit the instance XML with syntax highlighting, folding and live diagnostics.
- Review the instance notation, mathematical model and generated OPL.

The built-in checks validate instance data. Plan feasibility is a separate step performed by a solver.

## Install on Windows

Download **LotSizing-Setup-x64.exe** for 64-bit Windows or **LotSizing-Setup-x86.exe** for 32-bit Windows from the latest release, then run Setup with administrator approval. The offline installer includes .NET and Windows App SDK, with bundled Microsoft redistributables for Visual C++ and WebView2 when needed. The Setup is unsigned. The release includes the SHA-256 checksum. Installation and launch were tested on Windows 11 x64.

Pour démarrer en français, lancez **LotSizing** depuis le menu Démarrer. Sélectionnez **Saisie guidée** pour créer une instance ou **Instance importée** pour ouvrir un XML existant.

## Repository architecture

| Component | Purpose |
| --- | --- |
| LotSizing.Desktop | WinUI 3 application and embedded XML editor |
| LotSizing.Validation | Instance validation and diagnostics |
| LotSizing.Validation.Tests | Automated validation tests |
| dependencies/LotSizingDataModel | Pinned public data-model dependency |
| installer | Inno Setup definition |

## Build from source

```powershell
git clone --recurse-submodules https://github.com/Lemoine-OR/LotSizing.WinUI.git
cd LotSizing.WinUI
dotnet build LotSizing.WinUI.slnx -c Release -p:Platform=x64
dotnet test LotSizing.Validation.Tests -c Release --no-build
```

Developed and maintained by **David Lemoine — Lemoine-OR**.

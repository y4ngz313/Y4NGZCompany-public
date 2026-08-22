# Y4NGZCompany

Public source mirror for the five Y4NGZ Company-side BepInEx plugins and
their Thunderstore packages.

Found a bug or have a suggestion? Please open an issue on this repository's
[issue tracker](../../issues).

## Shipped plugins

| Thunderstore package | DLL | BepInEx GUID | Role |
|---|---|---|---|
| Contracted | `Y4NGZCompany.dll` | `com.y4ngz.company` | Contracts, escalations, ship systems, progression, and Company UI |
| LethalCCTV | `LethalCCTV.dll` | `com.y4ngz.company.lethalcctv` | Facility cameras and alarms, the mainframe and stashes, and the ship CCTV station |
| Y4NGZCore | `Y4NGZCore.dll` | `com.y4ngz.core` | Shared placement and runtime library used by Contracted and LethalCCTV |
| Y4NGZBloodFX | `Y4NGZBloodFX.dll` | `com.y4ngz.bloodfx` | Client-local HDRP blood decals, splatter, pooling, and the consumer API |
| Y4NGZAtmosphere | `Y4NGZAtmosphere.dll` | `com.y4ngz.atmosphere` | Company ambience, stings, and escalation audio |

The source remains in one repository, but these are separate plugins with
separate manifests, configuration files, assets, and release archives.

LethalCCTV requires both Y4NGZCore and the separately developed
`Y4NGZInteractions.dll` (`com.y4ngz.interactions`). Its Thunderstore package must
therefore be published only after both dependency packages are available.

## Build

```powershell
dotnet build .\Y4NGZCompany.slnx -c Release
```

Release builds netcode-patch the assemblies that contain RPCs and deploy to the
configured Gale profile. Debug builds compile only and can leave an older
deployable DLL in that profile. Use the release stager below when producing
packages; it redirects deployment into `release/build-deploy-sink/` so packaging
cannot overwrite the active playtest profile.

## Thunderstore Staging

```powershell
.\release\stage-all.ps1 -Version 1.0.0 -Package Y4NGZCore,Y4NGZBloodFX,LethalCCTV -NoZip
.\release\stage-all.ps1 -Version 1.0.0 -Package Y4NGZCore,Y4NGZBloodFX,LethalCCTV
```

The stager builds each selected project from current source, copies only that
package's owned runtime files, writes the manifest and authored README, verifies
the DLL version, dependency list, icon, and archive layout, then writes the zip
to `release/dist/` unless `-NoZip` is used.

For the current four-package release wave, publish in this order:

1. Y4NGZCore
2. Y4NGZInteractions
3. Y4NGZBloodFX
4. LethalCCTV


## Large Runtime Assets

Two runtime payload sets are too large for git and are not included in this
mirror:

- `lgucontracts.bundle` (~200 MB)
- `bundy.bundle` (~54 MB)

They ship inside the Thunderstore packages. All other bundles and audio are
tracked in git.

The `y4ngz-stadium/` bundles are also gitignored, but the Stadium/ending map was
deprecated and de-shipped in #416: nothing builds, packages or deploys them, and
no build requires them. They are kept locally only for whoever revives the feature.

Local-only working directories (docs archive, pipeline scripts, Unity editor
tooling, Blender artifacts) are intentionally untracked.

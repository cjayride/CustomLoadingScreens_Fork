# CustomLoadingScreens 0.9.22

## Goal
Honor modpack `config\...` paths for images/tips instead of always preferring bundled plugin-folder assets.

## Status
Completed (build ok).

## Changes
- `BepInExPlugin.cs`: `GetImagesDirectory` / `GetTipsDirectory` — configured `config\` (or non-default) paths win over bundled `CustomLoadingScreens` folder.
- Version 0.9.22

## Build
`dotnet build ... -p:SolutionDir=...` → `D:\AI-Agent-Projects\cjaycraft\CustomLoadingScreens_Fork\CustomLoadingScreens\bin\Release\net481\CustomLoadingScreens.dll`

---

# CustomLoadingScreens 0.9.20 (prior)

## Goal
Ship 0.9.20: portal tips, rotating images, no debug probes, GitHub tag + Thunderstore zip.

## Status
Completed.

## Git
- Commit `a95d42a` on `main`, pushed to `origin`
- Tag `v0.9.20` pushed
- GitHub release: https://github.com/cjayride/CustomLoadingScreens_Fork/releases/tag/v0.9.20

## Thunderstore zip
`D:\AI-Agent-Projects\cjaycraft\CustomLoadingScreens_Fork\dist\cjayride-CustomLoadingScreens-0.9.20.zip`
- 39 entries, DLL at root, images + tips.txt under `CustomLoadingScreens/`, no `plugins/` folder, no backslash paths

## DLL
`D:\AI-Agent-Projects\cjaycraft\CustomLoadingScreens_Fork\CustomLoadingScreens\bin\Release\net481\CustomLoadingScreens.dll` v0.9.20

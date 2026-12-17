# Publishing Body Finder to CKAN

The mod is hosted on GitHub. CKAN's bot reads the GitHub releases and the `.version` file inside the zip, so once the mod is listed, every new GitHub release shows up in CKAN automatically.

## First release (one time)
1. Create a public GitHub repo, `bernardoolivaaquino/BodyFinder`, and push this folder to it. The `.version` file's `URL` points at `main`, so use `main` as the default branch.
2. Run `.\build.ps1`, then create release `v1.0.3` and attach `dist\BodyFinder-1.0.3.zip`:
   `gh release create v1.0.3 dist\BodyFinder-1.0.3.zip --title "Body Finder 1.0.3" --notes-file CHANGELOG.md`
3. Ask CKAN to index it. Open a pull request on https://github.com/KSP-CKAN/NetKAN that adds `NetKAN/BodyFinder.netkan`, with the same content as `BodyFinder.netkan` in this folder. The PR's checks run the indexer against your release. When they pass and a CKAN team member merges the PR, the mod appears in CKAN, usually within a few hours.
   Alternative: open an issue there with the repo link, and the CKAN team writes the netkan file for you.

## Every later release
1. Bump the version in `GameData/BodyFinder/BodyFinder.version`, and in `AssemblyVersion`, `AssemblyFileVersion` and `KSPAssembly` at the top of `src/BodyFinder.cs`. `build.ps1` refuses to build if they disagree.
2. Add a CHANGELOG entry, then commit and push.
3. Run `.\build.ps1`, then `gh release create vX.Y.Z dist\BodyFinder-X.Y.Z.zip ...`.

You don't need to do anything else: CKAN picks it up on its next pass. You can watch the indexer at https://status.ksp-ckan.space/.

## Notes
- The zip must contain `GameData/BodyFinder/...` with forward slashes. `build.ps1` handles that; don't re-zip it with Windows' "Send to > Compressed folder" or `Compress-Archive`.
- If KSP gets a new version, raise `KSP_VERSION_MAX` in the `.version` file and make a new release.

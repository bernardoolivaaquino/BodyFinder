# Body Finder

A Kerbal Space Program 1.12.x plugin for the **Tracking Station**: search for any celestial body by name and jump the map camera to it, whether or not you have vessels nearby. Browse every system as a collapsible star > planet > moon tree. It's built for big planet-pack installs (Kopernicus, multi-star systems, barycenters).

## Features
- **Search** every body by name. Press Enter to jump to the first match and Esc to clear the search. Each result shows where the body sits, for example "in Kerbol > Jool".
- **Click to focus** the map camera on a body, with an optional zoom suited to the body's size.
- **System tree.** Planets are sorted by distance from their star, and each one shows how many moons it has.
- **Star systems kept separate.** Stars from planet packs get their own top-level entry instead of being listed as planets of the main star. Binary and triple star barycenters become one system, and double-planet barycenters stay among the planets. You can switch this off to see the raw hierarchy.
- The window can be moved and resized, and it remembers its position, size and which branches were open. It hides when you press F2.
- No dependencies.

## Install
- **CKAN:** search for *Body Finder*.
- **Manual:** download the zip from [Releases](https://github.com/bernardoolivaaquino/BodyFinder/releases) and copy its `GameData/BodyFinder` folder into your KSP `GameData` folder.

In the Tracking Station, click the magnifying-glass button on the stock toolbar.

## Building
`.\build.ps1` compiles with the .NET Framework C# compiler that ships with Windows and references your KSP install's assemblies. Pass `-KspPath` for a different install and `-Install` to copy the result into GameData. The release zip is written to `dist\`.

To release a new version, bump `GameData/BodyFinder/BodyFinder.version` and the assembly attributes at the top of `src/BodyFinder.cs`. Then run `.\build.ps1` and attach `dist\BodyFinder-x.y.z.zip` to a GitHub release. CKAN picks up new releases automatically.

## License
MIT. See [LICENSE](LICENSE).

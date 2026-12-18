# Source and build inputs

Run Build-Setup.ps1 in Windows PowerShell with the built-in .NET Framework compiler. The installer source is Setup-Flight-Controls-1.2.cs and FlightUpdate.cs. The Luau inputs are native_oppressor.controls-template.luau and the shipped script within payload.zip. The payload includes manual assets under mod/ and runtime notices under runtime/licenses/.

Configure OfficialGithubRepo to the exact repository before building. New-FlightUpdateRelease.ps1 needs the original publisher signing key; the key is not included. Use the full release tag (v1.2.0). Private GitHub releases require authorized sign-in; anonymous in-app downloads will be available only once the feed is public.
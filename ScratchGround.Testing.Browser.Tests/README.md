# ScratchGround.Testing.Browser.Tests

The web demo and the web Designer in a real Chromium. To run them, from the repository's root:

```
dotnet publish Fixtures/ScratchGround.Testing.App -c Release -p:UiAutomation=true -p:CompressionEnabled=false -o artifacts/testing-app
dotnet publish ScratchGround.Designer.Web -c Release -p:UiAutomation=true -p:CompressionEnabled=false -o artifacts/testing-designer
dotnet build ScratchGround.Testing.Browser.Tests
pwsh ScratchGround.Testing.Browser.Tests/bin/Debug/net11.0/playwright.ps1 install chromium
dotnet test ScratchGround.Testing.Browser.Tests --no-build
```

The pictures in `Pictures/chromium-linux` were made on GitHub's `ubuntu-24.04` image. Another Linux with other fonts will
not match them. On Windows and Mac there are none yet, so the picture tests say so and fail; leave them out with
`--filter Pictures!=yes`.

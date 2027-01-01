# ScratchGround.Testing.App

The web demo (`ScratchGround.Web.Scenes`) as an app the browser tests can read. Publish it before running them:

```
dotnet publish Fixtures/ScratchGround.Testing.App -c Release -p:UiAutomation=true -p:CompressionEnabled=false -o artifacts/testing-app
```

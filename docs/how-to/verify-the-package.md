# Verify the package and its signatures

This page explains what is signed in the RulesEngine NuGet package, how to check it, and what to do if your organization requires a trusted digital signature on every third-party DLL.

## What is signed

| Kind of signature | What it proves | Where it comes from |
| --- | --- | --- |
| **nuget.org repository signature** | The package is exactly what nuget.org received and has not changed since. | Added by nuget.org to every package. |
| **Authenticode signature** of `RulesEngine.dll` | Windows can show who published the assembly (for example, `Microsoft Corporation`). | Microsoft's code-signing service, applied by the release pipeline. |
| **Strong-name signature** | A stable assembly identity (public key token). It does not say who published it. | The project's own key (public half in [`signing/RulesEngine-publicKey.snk`](https://github.com/microsoft/RulesEngine/blob/main/signing/RulesEngine-publicKey.snk)). |
| **Sigstore signature and SBOM** | A signature for the `.nupkg` and a CycloneDX software bill of materials, attached to the GitHub release. | The `publish-nuget` workflow, for releases it publishes. See the Releases section of [GOVERNANCE.md](https://github.com/microsoft/RulesEngine/blob/main/GOVERNANCE.md). |

### Status by version

Checked in December 2026 on the packages published on nuget.org:

| Version | Authenticode on `RulesEngine.dll` | Strong-name public key token |
| --- | --- | --- |
| 3.4.0, 3.5.0, 5.0.3, 5.0.5, 5.0.6 | Valid, signed by `Microsoft Corporation` | `147cfe0bc87241c8` |
| 6.0.0 | Not signed | `e9a9a6d868fd62c3` (a different key) |
| 6.0.1 | Not signed | `147cfe0bc87241c8` |

Restoring the Authenticode signature for new releases is tracked in [issue 747](https://github.com/microsoft/RulesEngine/issues/747).

> [!NOTE]
> On .NET 5 and later, strong names are not validated at run time, and the strong-name identity mostly matters to .NET Framework applications that use the `netstandard2.0` build.

## Check a package yourself

Download the `.nupkg` (nuget.org, **Download package**) and run these commands in PowerShell.

```powershell
# The nuget.org repository signature (and an author signature, if there is one)
dotnet nuget verify --all .\RulesEngine.6.0.1.nupkg

# Unpack the package; a .nupkg is a zip file
Expand-Archive .\RulesEngine.6.0.1.nupkg -DestinationPath .\RulesEngine

# The Authenticode signature of an assembly (Windows). Status is Valid, NotSigned, and so on.
Get-AuthenticodeSignature .\RulesEngine\lib\net8.0\RulesEngine.dll | Format-List Status, SignerCertificate

# The strong-name public key token
([Reflection.AssemblyName]::GetAssemblyName((Resolve-Path .\RulesEngine\lib\net8.0\RulesEngine.dll)).GetPublicKeyToken() | ForEach-Object { $_.ToString('x2') }) -join ''
```

Check every target-framework folder under `lib` if your policy requires it. To verify a Sigstore signature, see the `cosign verify-blob` command in the Releases section of [GOVERNANCE.md](https://github.com/microsoft/RulesEngine/blob/main/GOVERNANCE.md).

## If your organization requires signed DLLs

The package depends on three third-party libraries, FastExpressionCompiler, FluentValidation and System.Linq.Dynamic.Core. Their DLLs (the versions we checked) are not Authenticode-signed either; they carry only the nuget.org repository signature. This project cannot sign them. These options work for all four libraries:

1. **Use a version whose `RulesEngine.dll` carries the Microsoft signature**, if its features are enough for you. The latest one that does is 5.0.6 (see the table above).
2. **Re-sign the assemblies with your own code-signing certificate** in your build, for example with `signtool sign` or the .NET `sign` tool, and publish them to your own package feed. Re-signing a strong-named assembly with Authenticode does not change its strong name.
3. **Mirror the package into a private feed** that your organization controls and verify the nuget.org repository signature (`dotnet nuget verify --all`) when you import it.
4. **Use the SBOM** attached to GitHub releases to list exactly which components you are shipping.

> [!IMPORTANT]
> Do not add a strong-name signature after an Authenticode signature. Strong-naming changes the file and invalidates the Authenticode signature. Strong-name first, Authenticode second.

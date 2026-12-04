using System.Buffers.Binary;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.MSBuild;
using ScratchGround.Visualiser.Analysis;

namespace ScratchGround.Tests;

[CollectionDefinition("MSBuild workspace compatibility", DisableParallelization = true)]
public sealed class MsBuildWorkspaceCompatibilityCollection;

[Collection("MSBuild workspace compatibility")]
public sealed class RoslynCompatibilitySpikeTests
{
    static RoslynCompatibilitySpikeTests()
    {
        MsBuildRegistration.EnsureRegistered();
    }

    [Fact]
    public async Task ProjectLoadResolvesOverloadedCallSiteAndSourceLocation()
    {
        using var workspace = MSBuildWorkspace.Create();
        var project = await workspace.OpenProjectAsync(FixturePath("AnalysisSpike.csproj"));
        var compilation = await project.GetCompilationAsync() ??
                          throw new InvalidOperationException("The sample project did not compile.");

        Assert.Empty(compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));

        var entryType = Assert.IsType<INamedTypeSymbol>(
            compilation.GetTypeByMetadataName("AnalysisSpike.Entry"), exactMatch: false);
        var runMembers = entryType.GetMembers("Run");
        var runMethod = Assert.IsType<IMethodSymbol>(Assert.Single(runMembers.ToArray()), exactMatch: false);
        var syntaxReferences = runMethod.DeclaringSyntaxReferences;
        var syntaxReference = Assert.Single(syntaxReferences.ToArray());
        var runDeclaration = Assert.IsType<MethodDeclarationSyntax>(
            await syntaxReference.GetSyntaxAsync(), exactMatch: false);
        var invocations = runDeclaration.DescendantNodes().OfType<InvocationExpressionSyntax>().ToArray();
        var invocation = Assert.Single(invocations);

        var semanticModel = compilation.GetSemanticModel(runDeclaration.SyntaxTree);
        var target = Assert.IsType<IMethodSymbol>(semanticModel.GetSymbolInfo(invocation).Symbol, exactMatch: false);
        var source = invocation.GetLocation().GetLineSpan();

        Assert.Equal("AnalysisSpike.Calculator", target.ContainingType.ToDisplayString());
        Assert.Equal("Add", target.Name);
        Assert.Equal(SpecialType.System_Int32, target.Parameters[0].Type.SpecialType);
        Assert.Equal("Caller.cs", Path.GetFileName(source.Path));
        Assert.Equal(13, source.StartLinePosition.Line + 1);
    }

    [Fact]
    public async Task CompiledMetadataSpikeResolvesTheSameOverloadFromEmittedAssembly()
    {
        using var workspace = MSBuildWorkspace.Create();
        var project = await workspace.OpenProjectAsync(FixturePath("AnalysisSpike.csproj"));
        var compilation = await project.GetCompilationAsync() ??
                          throw new InvalidOperationException("The sample project did not compile.");
        using var assembly = new MemoryStream();
        var emitResult = compilation.Emit(assembly);

        Assert.True(emitResult.Success, string.Join(Environment.NewLine,
            emitResult.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));

        assembly.Position = 0;
        using var peReader = new PEReader(assembly);
        MetadataReader metadata = peReader.GetMetadataReader();
        MethodDefinitionHandle entryMethodHandle = FindMethod(metadata, "AnalysisSpike.Entry", "Run");
        MethodDefinition entryMethod = metadata.GetMethodDefinition(entryMethodHandle);
        var il = peReader.GetMethodBody(entryMethod.RelativeVirtualAddress).GetILBytes();
        var callOffset = il.IndexOf((byte)0x28);
        Assert.True(callOffset >= 0);

        var methodToken = BinaryPrimitives.ReadInt32LittleEndian(il.AsSpan(callOffset + 1, sizeof(int)));
        EntityHandle targetHandle = MetadataTokens.EntityHandle(methodToken);
        Assert.Equal(HandleKind.MethodDefinition, targetHandle.Kind);

        MethodDefinition targetMethod = metadata.GetMethodDefinition((MethodDefinitionHandle)targetHandle);
        Assert.Equal("Add", metadata.GetString(targetMethod.Name));
        Assert.Equal("AnalysisSpike.Calculator", GetDeclaringTypeName(metadata, (MethodDefinitionHandle)targetHandle));

        BlobReader signature = metadata.GetBlobReader(targetMethod.Signature);
        Assert.False(signature.ReadSignatureHeader().IsGeneric);
        Assert.Equal(2, signature.ReadCompressedInteger());
        Assert.Equal(SignatureTypeCode.Int32, signature.ReadSignatureTypeCode());
        Assert.Equal(SignatureTypeCode.Int32, signature.ReadSignatureTypeCode());
    }

    [Theory]
    [InlineData("AnalysisSpike.sln")]
    [InlineData("AnalysisSpike.slnx")]
    public async Task SolutionFormatsLoadTheSampleProject(string solutionName)
    {
        using var workspace = MSBuildWorkspace.Create();
        var solution = await workspace.OpenSolutionAsync(FixturePath(solutionName));

        Assert.Equal("AnalysisSpike", Assert.Single(solution.Projects).Name);
    }

    [Fact]
    public async Task RepositorySlnxLoadsTheVisualiserProject()
    {
        using var workspace = MSBuildWorkspace.Create();
        var solutionPath = Path.Combine(RepositoryRoot(), "ScratchGround.slnx");
        var solution = await workspace.OpenSolutionAsync(solutionPath);

        Assert.Contains(solution.Projects, project => project.Name == "ScratchGround.Visualiser");
    }

    private static string FixturePath(string fileName) =>
        Path.Combine(RepositoryRoot(), "ScratchGround.Tests", "AnalysisFixtures", "WorkspaceSpike", fileName);

    private static MethodDefinitionHandle FindMethod(MetadataReader metadata, string typeName, string methodName)
    {
        foreach (TypeDefinitionHandle typeHandle in metadata.TypeDefinitions)
        {
            TypeDefinition type = metadata.GetTypeDefinition(typeHandle);
            if (GetTypeName(metadata, type) != typeName)
            {
                continue;
            }

            foreach (MethodDefinitionHandle methodHandle in type.GetMethods())
            {
                if (metadata.GetString(metadata.GetMethodDefinition(methodHandle).Name) == methodName)
                {
                    return methodHandle;
                }
            }
        }

        throw new InvalidOperationException($"Could not find {typeName}.{methodName} in the sample assembly.");
    }

    private static string GetDeclaringTypeName(MetadataReader metadata, MethodDefinitionHandle methodHandle)
    {
        foreach (TypeDefinitionHandle typeHandle in metadata.TypeDefinitions)
        {
            if (metadata.GetTypeDefinition(typeHandle).GetMethods().Contains(methodHandle))
            {
                return GetTypeName(metadata, metadata.GetTypeDefinition(typeHandle));
            }
        }

        throw new InvalidOperationException("Could not find the called method's declaring type.");
    }

    private static string GetTypeName(MetadataReader metadata, TypeDefinition type)
    {
        string typeName = metadata.GetString(type.Name);
        string typeNamespace = metadata.GetString(type.Namespace);
        return typeNamespace.Length == 0 ? typeName : $"{typeNamespace}.{typeName}";
    }

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "ScratchGround.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException("Could not find the ScratchGround solution root.");
    }
}
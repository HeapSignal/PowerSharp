// The app whose size is the one of NFR-NFR-141 for loading and saving (T35.08.05): it loads a PPTX file, changes it and saves it, and uses nothing else of the
// library. CI publishes it for linux-x64 and tools/SizeCheck compares its size with eng/size-budgets.json.
// Every RID that publishes it is listed, so that the restore needs no "-r": that would give the RID to the referenced projects, whose lock files do not have it.
#:project ../../src/PowerSharp/PowerSharp.csproj
#:property PublishAot=true
#:property RestorePackagesWithLockFile=false
#:property RuntimeIdentifiers=win-x64;linux-x64;linux-arm64;osx-arm64
#:property TrimMode=full
#:property InvariantGlobalization=true
#:property XmlResolverIsNetworkingEnabledByDefault=false
#:property ImplicitUsings=enable
#:property IlcTreatWarningsAsErrors=true
#:property TrimmerSingleWarn=false
#:property IlcGenerateMstatFile=true
#:property NativeIntermediateOutputPath=$(MSBuildProjectDirectory)/../../artifacts/size/native/

using PowerSharp;

using var file = new MemoryStream();
using (var created = Presentation.Create())
{
    _ = created.Slides.Add(created.Layouts[0]);
    created.Save(file, DocumentFormat.Pptx);
}

file.Position = 0;
using var loaded = Presentation.Load(file);
loaded.Slides[0].Name = "size probe";
using var output = new MemoryStream();
loaded.Save(output, DocumentFormat.Pptx);
Console.WriteLine(output.Length > 0 ? loaded.Slides[0].Name : "empty");

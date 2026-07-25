using Mono.Cecil;

// Pre-flight check.
//
// A Harmony patch whose target method no longer exists throws at plugin load and takes the whole
// mod down. That is exactly what a game update does to a mod, and it is silent until someone
// launches the game. This reads the HarmonyPatch attributes straight out of the built mod and
// confirms every target still exists in the game assembly, so the failure shows up at build time.

if (args.Length < 2)
{
    Console.Error.WriteLine("usage: VerifyPatchTargets <ElevatorRedux.dll> <Managed dir>");
    return 2;
}

var modPath = args[0];
var managedDir = args[1];

var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(managedDir);

var readerParams = new ReaderParameters { AssemblyResolver = resolver };
var mod = AssemblyDefinition.ReadAssembly(modPath, readerParams);

var gameAssemblies = new List<AssemblyDefinition>();
foreach (var name in new[] { "Assembly-CSharp.dll", "Mirror.dll" })
{
    var path = Path.Combine(managedDir, name);
    if (File.Exists(path)) gameAssemblies.Add(AssemblyDefinition.ReadAssembly(path, readerParams));
}

// Private fields reached through Harmony's AccessTools, which are just as breakable as a method
// target but are plain strings in the source, so they cannot be discovered from attributes.
var fieldTargets = new (string Type, string Field)[]
{
    ("ElevatorManager", "checkCollider"),
    ("ElevatorManager", "allFloors"),
    ("ElevatorManager", "_currentFloorIndex"),
    ("GameBase", "gameFeedbacks"),
    ("GameBase", "onProfitEvent"),
    ("GameBase", "onLossEvent"),
    ("GameBase", "onTieEvent"),
    ("AllPlayersTriggerZone", "checkCollider"),
    ("VehicleDoors", "animator"),
};

// Reached by reflection rather than by a HarmonyPatch attribute, so nothing above can catch a
// rename. The DevKit's progression levers live here.
var optionalTargets = new List<(string Type, string Member, bool IsMethod)>
{
    ("GameManager", "ProgressFloor", true),
    ("GameManager", "ProgressNextQuota", true),
    ("GameManager", "_gs", false),
    ("ElevatorManager", "SetButtons", true),
};

// The CaseOpening shim is resolved by name at runtime, so nothing here can catch a typo. Check it
// too when the assembly is reachable. Absence is fine - the shim is meant to no-op without it.
foreach (var extra in args.Skip(2))
{
    if (!File.Exists(extra))
    {
        Console.WriteLine($"  --  optional assembly not found, skipping: {extra}");
        continue;
    }

    gameAssemblies.Add(AssemblyDefinition.ReadAssembly(extra, readerParams));
    optionalTargets.AddRange(new (string, string, bool)[]
    {
        ("MoreGamesBase.CaseOpening", "IsolateCameraAndAssets", true),
        ("MoreGamesBase.CaseOpening", "nextAvailableLayer", false),
        ("MoreGamesBase.CaseOpening", "instanceLayer", false),
    });
}

var failures = new List<string>();
var checkedCount = 0;

foreach (var type in mod.MainModule.Types)
{
    foreach (var attribute in type.CustomAttributes)
    {
        if (attribute.AttributeType.Name != "HarmonyPatch") continue;
        if (attribute.ConstructorArguments.Count < 2) continue;

        if (attribute.ConstructorArguments[0].Value is not TypeReference targetTypeRef) continue;
        if (attribute.ConstructorArguments[1].Value is not string targetMethod) continue;

        checkedCount++;
        var targetType = Resolve(targetTypeRef.FullName);

        if (targetType is null)
        {
            failures.Add($"{type.Name}: type '{targetTypeRef.FullName}' not found in the game assemblies");
            continue;
        }

        if (!targetType.Methods.Any(m => m.Name == targetMethod))
        {
            var near = targetType.Methods
                .Where(m => m.Name.Contains(targetMethod, StringComparison.OrdinalIgnoreCase)
                            || targetMethod.Contains(m.Name, StringComparison.OrdinalIgnoreCase))
                .Select(m => m.Name)
                .Distinct()
                .Take(5)
                .ToArray();

            var hint = near.Length > 0 ? $" (did you mean: {string.Join(", ", near)})" : "";
            failures.Add($"{type.Name}: {targetTypeRef.Name}::{targetMethod} not found{hint}");
            continue;
        }

        Console.WriteLine($"  ok  {targetTypeRef.Name}::{targetMethod}");
    }
}

foreach (var (typeName, fieldName) in fieldTargets)
{
    checkedCount++;
    var targetType = Resolve(typeName);
    if (targetType is null)
    {
        failures.Add($"AccessTools: type '{typeName}' not found");
        continue;
    }

    if (targetType.Fields.All(f => f.Name != fieldName))
    {
        failures.Add($"AccessTools: {typeName}.{fieldName} not found");
        continue;
    }

    Console.WriteLine($"  ok  {typeName}.{fieldName} (field)");
}

foreach (var (typeName, member, isMethod) in optionalTargets)
{
    checkedCount++;
    var targetType = Resolve(typeName);
    if (targetType is null)
    {
        failures.Add($"CaseOpening shim: type '{typeName}' not found");
        continue;
    }

    var exists = isMethod
        ? targetType.Methods.Any(m => m.Name == member)
        : targetType.Fields.Any(f => f.Name == member);

    if (!exists)
    {
        failures.Add($"CaseOpening shim: {typeName}.{member} not found");
        continue;
    }

    Console.WriteLine($"  ok  {typeName}.{member} ({(isMethod ? "method" : "field")}, reflective)");
}

Console.WriteLine();

if (failures.Count > 0)
{
    Console.Error.WriteLine($"FAILED - {failures.Count} of {checkedCount} patch targets are missing:");
    foreach (var failure in failures) Console.Error.WriteLine($"  - {failure}");
    return 1;
}

Console.WriteLine($"All {checkedCount} patch targets resolve against the installed game.");
return 0;

TypeDefinition? Resolve(string fullName)
{
    foreach (var assembly in gameAssemblies)
    {
        var found = assembly.MainModule.GetType(fullName);
        if (found is not null) return found;
    }

    return null;
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Resources;
using dnlib.DotNet;
using dnlib.DotNet.Emit;

internal static class PclPatcher
{
    private static readonly Dictionary<string, string> BamlReplacements = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // Dark gray palette (brush and color resources in Application.baml).
        { "#404040", "#DCDCDC" },
        { "#737373", "#A8A8A8" },
        { "#a6a6a6", "#6E6E6E" },
        { "#cccccc", "#565656" },
        { "#ebebeb", "#3A3A3A" },
        { "#f0f0f0", "#2C2C2C" },
        { "#f5f5f5", "#222222" },
        // White overlay brushes and red error colors.
        { "#55ffffff", "#22FFFFFF" },
        { "#bbffffff", "#33FFFFFF" },
        { "#80fbdddd", "#806B2B2B" },
        { "#ff4c4c", "#ff7a7a" },
        { "#ce2111", "#d9534f" },
        { "#F1FFFFFF", "#F01E2024" },
        // Hardcoded dialog / overlay colors.
        { "#FBFBFB", "#1E2024" },
        { "#FF5C5C5C", "#FFB0B0B0" },
        { "#DDDDDDDD", "#DD1E2024" }
    };

    private static readonly Dictionary<string, string> StringReplacements = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // MyHint.xaml.vb color themes.
        { "#d9ecff", "#1e2f47" },
        { "#1172D4", "#3e8ede" },
        { "#0F64B8", "#7cb8ff" },
        { "#ffdddf", "#3a2226" },
        { "#d82929", "#e05a5a" },
        { "#bf0b0b", "#ff8f8f" },
        { "#ffebd7", "#3a2f20" },
        { "#f57a00", "#ffa24d" },
        { "#d86c00", "#ffb067" },
        // Small tag backgrounds in download/instance lists.
        { "#11000000", "#22FFFFFF" },
        { "#0A000000", "#22FFFFFF" }
    };

    private static int Main(string[] args)
    {
        if (args.Length != 3)
        {
            Console.WriteLine("usage: PclPatcher <input.exe> <helper.dll> <output.exe>");
            return 1;
        }

        string input = args[0];
        string helper = args[1];
        string output = args[2];

        ModuleDefMD module = ModuleDefMD.Load(File.ReadAllBytes(input));
        try
        {
            PatchBaml(module);
            PatchStrings(module);
            PatchModSecret(module);
            PatchMyCard(module);
            PatchMyRadioButtonPill(module);
            InjectHelper(module, helper);
            AddHelperResource(module, helper);
            AddHelperPrefix(module);
            module.Write(output);
            Console.WriteLine("PATCH_OK " + output);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("PATCH_FAILED: " + ex);
            return 2;
        }
        finally
        {
            module.Dispose();
        }
    }

    private static TypeDef FindType(ModuleDef module, string fullName)
    {
        foreach (TypeDef type in module.GetTypes())
        {
            if (type.FullName == fullName) return type;
        }
        throw new Exception("Type not found: " + fullName);
    }

    private static FieldDef FindField(TypeDef type, string name)
    {
        foreach (FieldDef field in type.Fields)
        {
            if (field.Name == name) return field;
        }
        throw new Exception("Field not found: " + type.FullName + "." + name);
    }

    private static MethodDef FindMethod(TypeDef type, string name)
    {
        foreach (MethodDef method in type.Methods)
        {
            if (method.Name == name && method.HasBody) return method;
        }
        throw new Exception("Method not found: " + type.FullName + "." + name);
    }

    private static void PatchBaml(ModuleDef module)
    {
        EmbeddedResource target = null;
        foreach (Resource resource in module.Resources)
        {
            var embedded = resource as EmbeddedResource;
            if (embedded != null && embedded.Name == "Plain Craft Launcher 2.g.resources")
            {
                target = embedded;
                break;
            }
        }
        if (target == null) throw new Exception("Main resources not found.");

        byte[] resourceBytes;
        var dataReader = target.CreateReader();
        resourceBytes = dataReader.ReadBytes((int)dataReader.Length);

        var entries = new List<KeyValuePair<string, byte[]>>();
        using (var inputStream = new MemoryStream(resourceBytes))
        using (var reader = new ResourceReader(inputStream))
        {
            var enumerator = reader.GetEnumerator();
            while (enumerator.MoveNext())
            {
                string key = (string)enumerator.Key;
                var stream = enumerator.Value as Stream;
                if (stream == null)
                {
                    throw new Exception("Unexpected non-stream resource: " + key);
                }
                byte[] data;
                using (var copy = new MemoryStream())
                {
                    stream.CopyTo(copy);
                    data = copy.ToArray();
                }
                if (key.EndsWith(".baml", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var pair in BamlReplacements)
                    {
                        data = ReplaceSameLength(data, pair.Key, pair.Value);
                    }
                    if (key == "pages/pagelaunch/pageloginmsskin.baml")
                    {
                        data = ReplaceSameLength(data, "ColorBrush8", "ColorBrush7");
                    }
                }
                entries.Add(new KeyValuePair<string, byte[]>(key, data));
            }
        }

        byte[] newResourceBytes;
        using (var outputStream = new MemoryStream())
        {
            using (var writer = new ResourceWriter(outputStream))
            {
                foreach (var entry in entries)
                {
                    writer.AddResource(entry.Key, new MemoryStream(entry.Value));
                }
                writer.Generate();
            }
            newResourceBytes = outputStream.ToArray();
        }

        module.Resources.Remove(target);
        module.Resources.Add(new EmbeddedResource(target.Name, newResourceBytes, target.Attributes));
        Console.WriteLine("BAML_PATCHED entries=" + entries.Count);
    }

    private static byte[] ReplaceSameLength(byte[] data, string oldText, string newText)
    {
        if (oldText.Length != newText.Length)
        {
            throw new Exception("Replacement length mismatch: " + oldText + " -> " + newText);
        }
        byte[] oldBytes = System.Text.Encoding.ASCII.GetBytes(oldText);
        byte[] newBytes = System.Text.Encoding.ASCII.GetBytes(newText);
        if (oldBytes.Length == 0) return data;

        int matches = 0;
        for (int i = 0; i <= data.Length - oldBytes.Length; i++)
        {
            bool equal = true;
            for (int j = 0; j < oldBytes.Length; j++)
            {
                if (data[i + j] != oldBytes[j])
                {
                    equal = false;
                    break;
                }
            }
            if (!equal) continue;
            for (int j = 0; j < newBytes.Length; j++) data[i + j] = newBytes[j];
            matches++;
            i += oldBytes.Length - 1;
        }
        if (matches > 0)
        {
            Console.WriteLine("  baml replace " + oldText + " -> " + newText + " x" + matches);
        }
        return data;
    }

    private static void PatchStrings(ModuleDef module)
    {
        foreach (TypeDef type in module.GetTypes())
        {
            foreach (MethodDef method in type.Methods)
            {
                if (!method.HasBody) continue;
                foreach (Instruction instruction in method.Body.Instructions)
                {
                    if (instruction.OpCode != OpCodes.Ldstr) continue;
                    string value = instruction.Operand as string;
                    string replacement;
                    if (value != null && StringReplacements.TryGetValue(value, out replacement))
                    {
                        instruction.Operand = replacement;
                    }
                }
            }
        }
        Console.WriteLine("STRING_LITERALS_PATCHED");
    }

    private static Instruction FindAssignment(MethodDef method, FieldDef field)
    {
        foreach (Instruction instruction in method.Body.Instructions)
        {
            if (instruction.OpCode == OpCodes.Stsfld && instruction.Operand == field)
            {
                return instruction;
            }
        }
        return null;
    }

    private static void SetMyColorAssignment(MethodDef cctor, FieldDef field, double r, double g, double b)
    {
        var instructions = cctor.Body.Instructions;
        for (int i = 4; i < instructions.Count; i++)
        {
            if (instructions[i].OpCode != OpCodes.Stsfld || instructions[i].Operand != field) continue;
            // r, g, b, newobj MyColor(double,double,double), stsfld
            if (instructions[i - 1].OpCode != OpCodes.Newobj) continue;
            if (instructions[i - 2].OpCode != OpCodes.Ldc_R8) continue;
            if (instructions[i - 3].OpCode != OpCodes.Ldc_R8) continue;
            if (instructions[i - 4].OpCode != OpCodes.Ldc_R8) continue;
            instructions[i - 4].Operand = r;
            instructions[i - 3].Operand = g;
            instructions[i - 2].Operand = b;
            return;
        }
        throw new Exception("Color assignment not found: " + field.Name);
    }

    private static void PatchBeforeAssignment(MethodDef method, FieldDef field, double oldValue, double newValue)
    {
        var instructions = method.Body.Instructions;
        for (int i = 0; i < instructions.Count; i++)
        {
            if (instructions[i].OpCode != OpCodes.Stsfld || instructions[i].Operand != field) continue;
            for (int j = i - 1; j >= 0 && j >= i - 18; j--)
            {
                if (instructions[j].OpCode == OpCodes.Ldc_R8 && instructions[j].Operand is double && (double)instructions[j].Operand == oldValue)
                {
                    instructions[j].Operand = newValue;
                    return;
                }
            }
            throw new Exception("Double constant " + oldValue + " not found before " + field.Name);
        }
    }

    private static void PatchBeforeAssignment(MethodDef method, FieldDef field, int oldValue, int newValue)
    {
        var instructions = method.Body.Instructions;
        for (int i = 0; i < instructions.Count; i++)
        {
            if (instructions[i].OpCode != OpCodes.Stsfld || instructions[i].Operand != field) continue;
            for (int j = i - 1; j >= 0 && j >= i - 18; j--)
            {
                if (instructions[j].OpCode == OpCodes.Ldc_I4 && instructions[j].Operand is int && (int)instructions[j].Operand == oldValue)
                {
                    instructions[j].Operand = newValue;
                    return;
                }
            }
            throw new Exception("Integer constant " + oldValue + " not found before " + field.Name);
        }
    }

    private static void PatchModSecret(ModuleDef module)
    {
        TypeDef modSecret = FindType(module, "PCL.ModSecret");
        MethodDef cctor = modSecret.FindStaticConstructor();
        if (cctor == null) throw new Exception("ModSecret static constructor not found.");
        cctor.Body.SimplifyMacros(cctor.Parameters);

        // Initial accent palette (dark-mode approximations; ThemeRefresh recomputes it on startup).
        SetMyColorAssignment(cctor, FindField(modSecret, "Color1"), 217, 228, 242);
        SetMyColorAssignment(cctor, FindField(modSecret, "Color2"), 61, 139, 242);
        SetMyColorAssignment(cctor, FindField(modSecret, "Color3"), 94, 165, 247);
        SetMyColorAssignment(cctor, FindField(modSecret, "Color4"), 134, 191, 251);
        SetMyColorAssignment(cctor, FindField(modSecret, "Color5"), 157, 201, 252);
        SetMyColorAssignment(cctor, FindField(modSecret, "Color6"), 16, 48, 79);
        SetMyColorAssignment(cctor, FindField(modSecret, "Color7"), 16, 54, 92);
        SetMyColorAssignment(cctor, FindField(modSecret, "ColorBg0"), 145, 180, 208);

        // Inverted gray palette.
        SetMyColorAssignment(cctor, FindField(modSecret, "ColorGray1"), 220, 220, 220);
        SetMyColorAssignment(cctor, FindField(modSecret, "ColorGray2"), 168, 168, 168);
        SetMyColorAssignment(cctor, FindField(modSecret, "ColorGray4"), 110, 110, 110);
        SetMyColorAssignment(cctor, FindField(modSecret, "ColorGray5"), 86, 86, 86);
        SetMyColorAssignment(cctor, FindField(modSecret, "ColorGray6"), 58, 58, 58);
        SetMyColorAssignment(cctor, FindField(modSecret, "ColorGray7"), 44, 44, 44);
        SetMyColorAssignment(cctor, FindField(modSecret, "ColorGray8"), 34, 34, 34);
        cctor.Body.OptimizeMacros();

        // ThemeRefresh: dark-mode HSL lightness values.
        MethodDef themeRefresh = FindMethod(modSecret, "ThemeRefresh");
        themeRefresh.Body.SimplifyMacros(themeRefresh.Parameters);
        FieldDef color1 = FindField(modSecret, "Color1");
        FieldDef color2 = FindField(modSecret, "Color2");
        FieldDef color3 = FindField(modSecret, "Color3");
        FieldDef color4 = FindField(modSecret, "Color4");
        FieldDef color5 = FindField(modSecret, "Color5");
        FieldDef color6 = FindField(modSecret, "Color6");
        FieldDef color7 = FindField(modSecret, "Color7");
        FieldDef color8 = FindField(modSecret, "Color8");
        FieldDef colorGray8 = FindField(modSecret, "ColorGray8");

        PatchBeforeAssignment(themeRefresh, color1, 25.0, 90.0);
        PatchBeforeAssignment(themeRefresh, color1, 0.3, 0.1);
        PatchBeforeAssignment(themeRefresh, color2, 45, 62);
        PatchBeforeAssignment(themeRefresh, color3, 55, 72);
        PatchBeforeAssignment(themeRefresh, color4, 65, 80);
        PatchBeforeAssignment(themeRefresh, color5, 80.0, 84.0);
        PatchBeforeAssignment(themeRefresh, color6, 91.0, 34.0);
        PatchBeforeAssignment(themeRefresh, color7, 95.0, 42.0);

        // ColorObject1 is only used as a drop-shadow color (cards and message boxes).
        // Keep it dark even though ColorBrush1 (text/border) becomes light.
        bool colorObjectPatched = false;
        var themeInstructions = themeRefresh.Body.Instructions;
        for (int i = 0; i < themeInstructions.Count; i++)
        {
            if (themeInstructions[i].OpCode != OpCodes.Ldstr || !"ColorObject1".Equals(themeInstructions[i].Operand)) continue;
            for (int j = i + 1; j < themeInstructions.Count && j <= i + 6; j++)
            {
                if (themeInstructions[j].OpCode == OpCodes.Ldsfld && themeInstructions[j].Operand == color1)
                {
                    themeInstructions[j].Operand = colorGray8;
                    colorObjectPatched = true;
                    break;
                }
            }
            break;
        }
        if (!colorObjectPatched) throw new Exception("ColorObject1 assignment not found.");
        themeRefresh.Body.OptimizeMacros();

        // Topbar gradient and main background gradient are inside the ThemeRefreshMain lambda.
        TypeDef closure = null;
        foreach (TypeDef nested in modSecret.NestedTypes)
        {
            if (nested.Name == "_Closure$__")
            {
                closure = nested;
                break;
            }
        }
        if (closure == null) throw new Exception("ModSecret closure not found.");
        MethodDef lambda = null;
        foreach (MethodDef method in closure.Methods)
        {
            if (method.Name.String.IndexOf("_Lambda$__38-0", StringComparison.Ordinal) >= 0)
            {
                lambda = method;
                break;
            }
        }
        if (lambda == null) throw new Exception("ThemeRefreshMain lambda not found.");
        lambda.Body.SimplifyMacros(lambda.Parameters);
        int panelColorIndex = 0;
        foreach (Instruction instruction in lambda.Body.Instructions)
        {
            if (instruction.OpCode == OpCodes.Ldc_I4 && instruction.Operand is int)
            {
                int value = (int)instruction.Operand;
                if (value == 48) instruction.Operand = 32;
                else if (value == 54) instruction.Operand = 38;
                else if (value == 53) instruction.Operand = 30;
                else if (value == 47) instruction.Operand = 26;
            }
            else if (instruction.OpCode == OpCodes.Ldc_R8 && instruction.Operand is double)
            {
                double value = (double)instruction.Operand;
                if (value == 91.0)
                {
                    instruction.Operand = 13.0;
                }
                else if (value == 245.0)
                {
                    double[] panelColors = new double[] { 24.0, 25.0, 28.0 };
                    instruction.Operand = panelColors[Math.Min(panelColorIndex, 2)];
                    panelColorIndex++;
                }
            }
        }
        lambda.Body.OptimizeMacros();
        Console.WriteLine("IL_PATCHED");
    }

    private static void PatchMyCard(ModuleDef module)
    {
        TypeDef cardType = FindType(module, "PCL.MyCard");
        MethodDef ctor = null;
        foreach (MethodDef method in cardType.Methods)
        {
            if (method.IsConstructor && !method.IsStatic && method.Parameters.Count == 1)
            {
                ctor = method;
            }
        }
        if (ctor == null) throw new Exception("MyCard constructor not found.");
        ctor.Body.SimplifyMacros(ctor.Parameters);
        var instructions = ctor.Body.Instructions;
        bool patched = false;
        for (int i = 4; i < instructions.Count; i++)
        {
            if (instructions[i].OpCode != OpCodes.Call) continue;
            var called = instructions[i].Operand as IMethod;
            if (called == null || called.FullName.IndexOf("FromArgb", StringComparison.Ordinal) < 0) continue;
            if (instructions[i - 1].OpCode != OpCodes.Ldc_I4 || instructions[i - 2].OpCode != OpCodes.Ldc_I4 ||
                instructions[i - 3].OpCode != OpCodes.Ldc_I4 || instructions[i - 4].OpCode != OpCodes.Ldc_I4) continue;
            instructions[i - 4].Operand = 240; // alpha
            instructions[i - 3].Operand = 30;  // R
            instructions[i - 2].Operand = 32;  // G
            instructions[i - 1].Operand = 36;  // B
            patched = true;
            break;
        }
        if (!patched) throw new Exception("MyCard background color call not found.");
        ctor.Body.OptimizeMacros();
        Console.WriteLine("MYCARD_PATCHED");
    }

    private static void PatchMyRadioButtonPill(ModuleDef module)
    {
        // The top-bar tab buttons are white pills with accent-colored icon/text when selected.
        // Because the dark theme's accent brushes are light, the selected icon/text must use a
        // dedicated dark-on-white brush instead. The white pill background is kept as designed.
        TypeDef radioType = FindType(module, "PCL.MyRadioButton");
        MethodDef refresh = FindMethod(radioType, "RefreshColor");
        refresh.Body.SimplifyMacros(refresh.Parameters);
        var instructions = refresh.Body.Instructions;
        int patched = 0;

        // Animated checked state: the first two "ColorBrush3" references are icon Fill and label Foreground.
        for (int i = 0; i < instructions.Count && patched < 2; i++)
        {
            if (instructions[i].OpCode == OpCodes.Ldstr && "ColorBrush3".Equals(instructions[i].Operand))
            {
                instructions[i].Operand = "ColorBrushPillText";
                patched++;
            }
        }

        // Non-animated checked state: after "Background = new MyColor(255,255,255)" find the two
        // SetResourceReference("ColorBrush3") calls for the icon and the label.
        int directPatched = 0;
        for (int i = 3; i < instructions.Count && directPatched < 2; i++)
        {
            if (instructions[i].OpCode != OpCodes.Newobj) continue;
            var called = instructions[i].Operand as IMethod;
            if (called == null || called.FullName.IndexOf("MyColor::.ctor(System.Double,System.Double,System.Double)", StringComparison.Ordinal) < 0) continue;
            if (instructions[i - 1].OpCode != OpCodes.Ldc_R8 || instructions[i - 2].OpCode != OpCodes.Ldc_R8 || instructions[i - 3].OpCode != OpCodes.Ldc_R8) continue;
            if ((double)instructions[i - 1].Operand != 255.0 || (double)instructions[i - 2].Operand != 255.0 || (double)instructions[i - 3].Operand != 255.0) continue;
            bool setsBackground = false;
            for (int j = i + 1; j < instructions.Count && j <= i + 6; j++)
            {
                var method = instructions[j].Operand as IMethod;
                if ((instructions[j].OpCode == OpCodes.Callvirt || instructions[j].OpCode == OpCodes.Call) && method != null && method.FullName.IndexOf("set_Background", StringComparison.Ordinal) >= 0)
                {
                    setsBackground = true;
                    for (int k = j + 1; k < instructions.Count && k <= j + 20 && directPatched < 2; k++)
                    {
                        if (instructions[k].OpCode == OpCodes.Ldstr && "ColorBrush3".Equals(instructions[k].Operand))
                        {
                            instructions[k].Operand = "ColorBrushPillText";
                            directPatched++;
                        }
                    }
                    break;
                }
            }
            if (setsBackground) break;
        }
        if (patched < 2 || directPatched < 2) throw new Exception("MyRadioButton pill text not patched (animated=" + patched + ", direct=" + directPatched + ").");
        refresh.Body.OptimizeMacros();
        Console.WriteLine("MYRADIOBUTTON_PILL_PATCHED animated=" + patched + " direct=" + directPatched);
    }

    private static void AddHelperResource(ModuleDef module, string helperPath)
    {
        EmbeddedResource target = null;
        foreach (Resource resource in module.Resources)
        {
            var embedded = resource as EmbeddedResource;
            if (embedded != null && embedded.Name == "PCL.Resources.resources")
            {
                target = embedded;
                break;
            }
        }
        if (target == null) throw new Exception("PCL.Resources.resources not found.");

        var dataReader = target.CreateReader();
        byte[] resourceBytes = dataReader.ReadBytes((int)dataReader.Length);

        var entries = new List<KeyValuePair<string, byte[]>>();
        using (var inputStream = new MemoryStream(resourceBytes))
        using (var reader = new ResourceReader(inputStream))
        {
            var enumerator = reader.GetEnumerator();
            while (enumerator.MoveNext())
            {
                string key = (string)enumerator.Key;
                if (key == "PclDarkPatch") continue;
                byte[] data = enumerator.Value as byte[];
                if (data == null)
                {
                    throw new Exception("Unexpected non-byte[] resource in PCL.Resources.resources: " + key);
                }
                entries.Add(new KeyValuePair<string, byte[]>(key, data));
            }
        }
        entries.Add(new KeyValuePair<string, byte[]>("PclDarkPatch", File.ReadAllBytes(helperPath)));

        byte[] newResourceBytes;
        using (var outputStream = new MemoryStream())
        {
            using (var writer = new ResourceWriter(outputStream))
            {
                foreach (var entry in entries)
                {
                    writer.AddResource(entry.Key, entry.Value);
                }
                writer.Generate();
            }
            newResourceBytes = outputStream.ToArray();
        }

        module.Resources.Remove(target);
        module.Resources.Add(new EmbeddedResource(target.Name, newResourceBytes, target.Attributes));
        Console.WriteLine("HELPER_RESOURCE_EMBEDDED");
    }

    private static void AddHelperPrefix(ModuleDef module)
    {
        TypeDef application = FindType(module, "PCL.Application");
        MethodDef ctor = null;
        foreach (MethodDef method in application.Methods)
        {
            if (method.IsConstructor && !method.IsStatic && method.Parameters.Count == 1)
            {
                ctor = method;
                break;
            }
        }
        if (ctor == null) throw new Exception("Application constructor not found.");
        ctor.Body.SimplifyMacros(ctor.Parameters);
        var instructions = ctor.Body.Instructions;

        int stfldIndex = -1;
        for (int i = 0; i < instructions.Count; i++)
        {
            if (instructions[i].OpCode != OpCodes.Stfld) continue;
            var field = instructions[i].Operand as FieldDef;
            if (field != null && field.Name.ToString().IndexOf("Prefixes", StringComparison.Ordinal) >= 0)
            {
                stfldIndex = i;
                break;
            }
        }
        if (stfldIndex < 0) throw new Exception("Application prefixes field store not found.");

        int newarrIndex = -1;
        for (int i = stfldIndex - 1; i >= 0 && i >= stfldIndex - 80; i--)
        {
            if (instructions[i].OpCode == OpCodes.Newarr)
            {
                newarrIndex = i;
                break;
            }
        }
        if (newarrIndex < 1) throw new Exception("Application prefixes array creation not found.");
        Instruction lengthInstruction = instructions[newarrIndex - 1];
        if (lengthInstruction.OpCode != OpCodes.Ldc_I4 || Convert.ToInt32(lengthInstruction.Operand) != 13)
        {
            throw new Exception("Unexpected Application prefixes array length: " + lengthInstruction.OpCode + " " + lengthInstruction.Operand);
        }
        lengthInstruction.Operand = 14;

        // The string array is on the stack at this point; append the new prefix.
        instructions.Insert(stfldIndex, Instruction.Create(OpCodes.Dup));
        instructions.Insert(stfldIndex + 1, Instruction.Create(OpCodes.Ldc_I4, 13));
        instructions.Insert(stfldIndex + 2, Instruction.Create(OpCodes.Ldstr, "PclDarkPatch"));
        instructions.Insert(stfldIndex + 3, Instruction.Create(OpCodes.Stelem_Ref));
        ctor.Body.OptimizeMacros();
        Console.WriteLine("HELPER_PREFIX_ADDED");
    }

    private static void InjectHelper(ModuleDef module, string helperPath)
    {
        TypeDef application = FindType(module, "PCL.Application");
        MethodDef startup = FindMethod(application, "Application_Startup");
        startup.Body.SimplifyMacros(startup.Parameters);

        ModuleDefMD helperModule = ModuleDefMD.Load(File.ReadAllBytes(helperPath));
        try
        {
            TypeDef helperType = FindType(helperModule, "PclDarkPatch.DarkPatch");
            MethodDef helperMethod = FindMethod(helperType, "Apply");
            var importer = new Importer(module, ImporterOptions.TryToUseTypeDefs);
            IMethod imported = importer.Import(helperMethod);
            startup.Body.Instructions.Insert(0, Instruction.Create(OpCodes.Call, imported));
            startup.Body.OptimizeMacros();
        }
        finally
        {
            helperModule.Dispose();
        }
        Console.WriteLine("HELPER_INJECTED");
    }
}

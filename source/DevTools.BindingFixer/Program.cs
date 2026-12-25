using DevTools.BindingFixer;

if (args is not [var folder, var references] || !Directory.Exists(folder) || !File.Exists(references))
{
    Console.Error.WriteLine("Usage: DevTools.BindingFixer <folder of DLLs that load together> <file with one reference path per line>");
    return 2;
}

foreach (var (file, calls) in InitSetterFixer.Fix(folder, File.ReadAllLines(references)))
    Console.WriteLine($"{file}: {calls} init setter calls bound to the shipped build");
return 0;

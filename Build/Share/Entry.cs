// Two SDK-generated apphosts share the same assembly and the same catalogue.
// Selecting the executable from the package root starts paired mode. Running
// Files\Facet\Facet.exe directly starts the optional standalone app.
namespace Facet;
internal static class PortableEntry
{
    [STAThread]
    public static void Main(string[] args)
    {
        string entry=Path.GetFullPath(Path.GetDirectoryName(Environment.ProcessPath!)!);
        string home=Path.TrimEndingDirectorySeparator(Path.GetFullPath(AppContext.BaseDirectory));
        bool paired=string.Equals(entry,Path.GetFullPath(Path.Combine(home,"..","..")),StringComparison.OrdinalIgnoreCase);
        bool standalone=string.Equals(entry,home,StringComparison.OrdinalIgnoreCase);
        bool test=args.SequenceEqual(new[]{"--self-test"});
        if ((!paired&&!standalone) || (!test&&args.Length!=0)){
            Environment.ExitCode=64;
            return;
        }
        if(test){
            Program.Main([paired?"--link-self-test":"--self-test"]);
            return;
        }
        if(!File.Exists(Settings.Data("catalogue.json")) || (paired&&!File.Exists(SidekickHost.Executable))){
            MessageBox.Show("Extract the entire ZIP into one writable folder. Keep the Files folder beside the launcher.",
                "Sidekick + Facet",MessageBoxButton.OK,MessageBoxImage.Information);
            return;
        }
        Program.Main(paired?["--sidekick"]:[]);
    }
}

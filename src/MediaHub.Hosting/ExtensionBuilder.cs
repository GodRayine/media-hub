using MediaHub.Extensibility;

namespace MediaHub.Hosting;

public sealed class ExtensionBuilder(string owner) : ISourceExtensionRegistrar {
    internal readonly List<SectionContribution> Sections=[];
    internal readonly List<NavigationContribution> Navigation=[];
    internal readonly List<PageContribution> Pages=[];
    internal readonly List<ActionContribution> Actions=[];
    internal readonly List<SourceContribution> Sources=[];
    readonly HashSet<string> ids=new(StringComparer.Ordinal);
    void Claim(string id) {
        if(!id.StartsWith(owner+":",StringComparison.Ordinal)||id.Length<=owner.Length+1||!ids.Add(id))
            throw new InvalidOperationException("Invalid or duplicate contribution ID: "+id);
    }
    public void AddSection(SectionContribution section) { Claim(section.Id);Sections.Add(section); }
    public void AddNavigation(NavigationContribution navigation) { Claim(navigation.Id);Navigation.Add(navigation); }
    public void AddPage(PageContribution page) { Claim(page.Id);Pages.Add(page); }
    public void AddAction(ActionContribution action) { Claim(action.Id);Actions.Add(action); }
    public void AddSource(SourceContribution source){if(source.Id!=owner||Sources.Count!=0||source.Create==null)throw new InvalidOperationException("A source factory must use its package ID exactly once");Sources.Add(source);}
}

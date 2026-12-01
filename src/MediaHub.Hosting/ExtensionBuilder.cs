using MediaHub.Extensibility;

namespace MediaHub.Hosting;

public sealed class ExtensionBuilder(string owner) : IExtensionRegistrar {
    internal readonly List<SectionContribution> Sections=[];
    internal readonly List<NavigationContribution> Navigation=[];
    internal readonly List<PageContribution> Pages=[];
    internal readonly List<ActionContribution> Actions=[];
    readonly HashSet<string> ids=new(StringComparer.Ordinal);
    void Claim(string id) {
        if(!id.StartsWith(owner+":",StringComparison.Ordinal)||id.Length<=owner.Length+1||!ids.Add(id))
            throw new InvalidOperationException("Invalid or duplicate contribution ID: "+id);
    }
    public void AddSection(SectionContribution section) { Claim(section.Id);Sections.Add(section); }
    public void AddNavigation(NavigationContribution navigation) { Claim(navigation.Id);Navigation.Add(navigation); }
    public void AddPage(PageContribution page) { Claim(page.Id);Pages.Add(page); }
    public void AddAction(ActionContribution action) { Claim(action.Id);Actions.Add(action); }
}

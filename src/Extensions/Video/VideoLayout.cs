using MediaHub.Extensibility;
namespace MediaHub.Extensions.Video;
internal static class VideoLayout {
    // Absent optional content must not leave StackPanel spacing behind.
    internal static ViewNode WithoutEmptyGroups(this ViewNode node)=>node with{Children=node.Children
        .Where(n=>!(n.Kind is ViewKind.Column or ViewKind.Row&&n.Children.Count==0)&&!(n.Kind==ViewKind.Text&&n.Text.Length==0))
        .Select(WithoutEmptyGroups).ToArray()};
}

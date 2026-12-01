namespace MediaHub.Application.Contracts;

// Bookmarks/browser URLs are data, never extension packages or executable code.
public static class WebAddress {
    public static bool TryNormalize(string? value,out string address){
        address="";value=value?.Trim();
        if(string.IsNullOrEmpty(value)||value.Length>4096||value.Any(char.IsWhiteSpace)||value.Any(char.IsControl))return false;
        if(!value.Contains("://",StringComparison.Ordinal))value="https://"+value;
        if(!Uri.TryCreate(value,UriKind.Absolute,out var uri)||uri.Scheme is not ("http" or "https")||uri.UserInfo.Length!=0||uri.Host.Length==0)return false;
        address=uri.AbsoluteUri;return address.Length<=4096;
    }
}

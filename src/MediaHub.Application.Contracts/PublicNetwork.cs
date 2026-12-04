using System.Net;
namespace MediaHub.Application.Contracts;

public static class PublicNetwork {
    // Conservative global-unicast allowlist. LAN/metadata/transition/documentation
    // destinations belong to neither source scripts nor public URL downloads.
    public static bool IsPublic(IPAddress address){
        if(address.IsIPv4MappedToIPv6)address=address.MapToIPv4();var b=address.GetAddressBytes();
        if(b.Length==4)return !(b[0] is 0 or 10 or 127||b[0]>=224||b[0]==100&&b[1] is >=64 and <=127||b[0]==169&&b[1]==254||b[0]==172&&b[1] is >=16 and <=31||b[0]==192&&(b[1]==168||b[1]==0&&b[2] is 0 or 2||b[1]==88&&b[2]==99)||b[0]==198&&(b[1] is 18 or 19||b[1]==51&&b[2]==100)||b[0]==203&&b[1]==0&&b[2]==113);
        if(b.Length!=16||(b[0]&0xe0)!=0x20||address.ScopeId!=0)return false;
        if(b[0]==0x20&&b[1]==0x02)return false; //6to4 can embed a private IPv4 address.
        if(b[0]==0x20&&b[1]==0x01){if(b[2]==0x0d&&b[3]==0xb8||b[2]==0&&b[3]==0||b[2]==0&&b[3]==2||b[2]==0&&(b[3]&0xf0) is 0x10 or 0x20)return false;}
        return true;
    }
}

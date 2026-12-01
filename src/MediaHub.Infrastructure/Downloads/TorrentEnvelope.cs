namespace MediaHub.Infrastructure.Downloads;
internal static class TorrentEnvelope {
    // Bound recursive bencode parsing before entering the third-party parser.
    public static void Validate(byte[] bytes){
        if(bytes.Length is 0 or >8388608)throw new InvalidDataException("Metainfo size limit");
        int at=0,nodes=0;
        void Visit(int depth){
            if(depth>32||++nodes>200000||at>=bytes.Length)throw new InvalidDataException("Metainfo structure limit");
            byte token=bytes[at++];
            if(token is (byte)'d' or (byte)'l'){
                bool dictionary=token=='d';int entries=0;
                while(at<bytes.Length&&bytes[at]!='e'){
                    if(dictionary&&entries%2==0&&(bytes[at]<'0'||bytes[at]>'9'))throw new InvalidDataException("Invalid dictionary key");Visit(depth+1);entries++;
                }
                if(at>=bytes.Length||dictionary&&entries%2!=0)throw new InvalidDataException("Truncated metainfo");at++;return;
            }
            if(token=='i'){
                int start=at;if(at<bytes.Length&&bytes[at]=='-')at++;
                while(at<bytes.Length&&bytes[at]>='0'&&bytes[at]<='9')at++;
                if(at==start||at-start>21||at>=bytes.Length||bytes[at++]!='e')throw new InvalidDataException("Invalid metainfo integer");return;
            }
            if(token<'0'||token>'9')throw new InvalidDataException("Invalid metainfo token");long length=token-'0';int digits=1;
            while(at<bytes.Length&&bytes[at]>='0'&&bytes[at]<='9'){if(++digits>8)throw new InvalidDataException("Metainfo string length");length=length*10+bytes[at++]-'0';}
            if(at>=bytes.Length||bytes[at++]!=':'||length>bytes.Length-at)throw new InvalidDataException("Truncated metainfo string");at+=(int)length;
        }
        if(bytes[0]!='d')throw new InvalidDataException("Metainfo must be a dictionary");Visit(0);if(at!=bytes.Length)throw new InvalidDataException("Trailing metainfo data");
    }
}

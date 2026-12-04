using MediaHub.Application.Contracts;
using System.Globalization;
namespace MediaHub.Desktop;

// Bound native layout work by both element count and paragraph length. Locators
// keep the source anchor and UTF16 offset, independent of these visual parts.
sealed class BookWindow {
    internal sealed record Part(ReaderBlock Block,int Start,int Length){
        internal ReaderSpan[] Spans(){
            int offset=0;var spans=new List<ReaderSpan>();foreach(var span in Block.Spans){int first=Math.Max(Start,offset),end=Math.Min(Start+Length,offset+span.Text.Length);if(end>first)spans.Add(span with{Text=span.Text.Substring(first-offset,end-first)});offset+=span.Text.Length;}return spans.ToArray();
        }
    }
    internal const int Count=80;
    internal readonly Part[] Parts;
    internal BookWindow(IReadOnlyList<ReaderBlock> blocks){
        var parts=new List<Part>();foreach(var block in blocks){
            if(block.Text.Length==0){parts.Add(new(block,0,0));continue;}
            var boundaries=block.Text.Length>4096?StringInfo.ParseCombiningCharacters(block.Text):[];
            for(int start=0;start<block.Text.Length;){
                int end=Math.Min(start+4096,block.Text.Length);
                if(end<block.Text.Length){
                    int word=end;while(word>Math.Max(start+2048,end-256)&&!char.IsWhiteSpace(block.Text[word-1]))word--;if(char.IsWhiteSpace(block.Text[word-1]))end=word;
                    int boundary=Array.BinarySearch(boundaries,end);if(boundary<0)boundary=~boundary-1;end=boundaries[Math.Max(0,boundary)];if(end<=start)throw new InvalidDataException("Book text element exceeds the native layout budget");
                }
                parts.Add(new(block,start,end-start));start=end;
            }
        }
        Parts=parts.ToArray();
    }
    internal int Start(ReadingPosition? position,int previous){
        if(position==null)return 0;int index=Array.FindIndex(Parts,p=>p.Block.Id==position.Anchor&&position.Offset>=p.Start&&(position.Offset<p.Start+p.Length||position.Offset==p.Block.Text.Length&&p.Start+p.Length==p.Block.Text.Length));if(index<0)return Math.Clamp(previous,0,Math.Max(0,(Parts.Length-1)/Count*Count));return index/Count*Count;
    }
}

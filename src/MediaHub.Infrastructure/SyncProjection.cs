using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using MediaHub.Application.Contracts;
using Microsoft.Data.Sqlite;
namespace MediaHub.Infrastructure;

public sealed partial class SqliteProfile {
    internal sealed record PortableRevision(Guid Document,Guid Id,string Sha256,string Bytes,Guid[] Parents,DateTimeOffset CreatedUtc);
    internal sealed record PortableDocument(string Title,string Format,int Sections,PortableRevision Root);
    internal sealed record PortableReading(Guid Document,ReadingPosition? Position);
    internal sealed record PortableBookmark(Guid Document,ReadingBookmark? Bookmark,bool Deleted);
    internal sealed record PortableSite(string Name,string Url,bool Deleted);
    internal sealed record PortableProgress(string PositionMs,string DurationMs,bool Completed);
    internal sealed record SiteState(Guid Id,string Name,string Url);
    static readonly JsonSerializerOptions StrictSync=new(){UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
    bool suppressSyncProjection;
    static T SyncValue<T>(SyncOperation op)=>op.Payload.Deserialize<T>(StrictSync)??throw new SyncProtocolException("invalid-payload");
    static bool IsHash(string value)=>value is {Length:64}&&value.All(c=>char.IsAsciiHexDigit(c)&&!char.IsAsciiLetterLower(c));
    static Guid EntityGuid(SyncOperation op)=>Guid.TryParseExact(op.EntityId,"N",out var id)&&id!=Guid.Empty?id:throw new SyncProtocolException("invalid-entity-id");
    static DocumentLibrary.Revision RevisionValue(PortableRevision value){
        if(value.Document==Guid.Empty||value.Id==Guid.Empty||!IsHash(value.Sha256)||value.Parents==null||value.Parents.Length>16||value.Parents.Distinct().Count()!=value.Parents.Length||value.Parents.Contains(value.Id)||value.Parents.Contains(Guid.Empty)||value.CreatedUtc==default||value.CreatedUtc.Offset!=TimeSpan.Zero)throw new SyncProtocolException("invalid-revision");
        long bytes=SyncWire.Counter(value.Bytes);if(bytes>DocumentLibrary.MaxFileBytes)throw new SyncProtocolException("asset-quota");return new(value.Id,value.Sha256,bytes,value.Parents,value.CreatedUtc);
    }
    static void ValidReading(ReadingPosition p){if(p.Revision==Guid.Empty||p.Section is <0 or >1000000||p.Anchor==null||p.Anchor.Length>1024||p.Anchor.Any(char.IsControl)||p.Offset is <0 or >2000000||!double.IsFinite(p.Scale)||p.Scale is <.5 or >3)throw new SyncProtocolException("invalid-reading-position");}
    partial void ValidateSyncPayload(SyncOperation op){
        switch(op.Actor.Dataset,op.EntityKind){
            case ("documents","document"):{var id=EntityGuid(op);var d=SyncValue<PortableDocument>(op);if(d.Title==null||d.Title.Length is <1 or >512||d.Title.Any(char.IsControl)||d.Format is not ("pdf" or "epub" or "fb2")||d.Sections is <0 or >1000000||d.Sections==0&&d.Format!="pdf"||d.Root.Document!=id||d.Root.Parents.Length!=0)throw new SyncProtocolException("invalid-document");RevisionValue(d.Root);break;}
            case ("documents","revision"):{var id=EntityGuid(op);var r=SyncValue<PortableRevision>(op);if(id!=r.Id||r.Parents.Length==0)throw new SyncProtocolException("invalid-revision");RevisionValue(r);break;}
            case ("documents","preferred"):{EntityGuid(op);if(!Guid.TryParseExact(op.Payload.GetString(),"N",out var id)||id==Guid.Empty)throw new SyncProtocolException("invalid-preference");break;}
            case ("documents","reading"):{var id=EntityGuid(op);var p=SyncValue<PortableReading>(op);if(p.Document!=id||p.Position==null)throw new SyncProtocolException("invalid-reading-position");ValidReading(p.Position);break;}
            case ("documents","bookmark"):{var id=EntityGuid(op);var b=SyncValue<PortableBookmark>(op);if(b.Document==Guid.Empty||!b.Deleted&&(b.Bookmark==null||b.Bookmark.Id!=id||b.Bookmark.Title==null||b.Bookmark.Title.Length is <1 or >256||b.Bookmark.Title.Any(char.IsControl)))throw new SyncProtocolException("invalid-bookmark");if(b.Bookmark!=null)ValidReading(b.Bookmark.Position);break;}
            case ("progress","playback"):{if(!IsHash(op.EntityId))throw new SyncProtocolException("invalid-asset-id");var p=SyncValue<PortableProgress>(op);long n=SyncWire.Counter(p.PositionMs,true),length=SyncWire.Counter(p.DurationMs);if(n>length)throw new SyncProtocolException("invalid-playback-position");break;}
            case ("settings","theme"):if(op.EntityId!="app"||op.Payload.ValueKind!=JsonValueKind.String||op.Payload.GetString() is not ("dark" or "light" or "system"))throw new SyncProtocolException("invalid-portable-setting");break;
            case ("sources","site"):{EntityGuid(op);var site=SyncValue<PortableSite>(op);if(site.Name==null||site.Name.Length is <1 or >120||site.Name.Any(char.IsControl)||!WebAddress.TryNormalize(site.Url,out var url)||url!=site.Url)throw new SyncProtocolException("invalid-site");break;}
            default:throw new SyncProtocolException("unsupported-entity-kind");
        }
    }
    void StoreSyncSetting(SqliteTransaction tx,string owner,string key,string json){using var c=SyncCommand("INSERT INTO settings VALUES($o,$k,$j,1) ON CONFLICT(owner,key) DO UPDATE SET json=$j,revision=revision+1",tx,("$o",owner),("$k",key),("$j",json));c.ExecuteNonQuery();}
    partial void ApplySyncProjection(SqliteTransaction tx,SyncOperation op,IReadOnlyList<SyncOperation> heads,Guid preferred){
        if(suppressSyncProjection)return;var selected=heads.Single(h=>h.Id==preferred);
        if(op.Actor.Dataset=="progress"){
            var value=SyncValue<PortableProgress>(selected);StoreSyncSetting(tx,"sync.playback",op.EntityId,JsonSerializer.Serialize(new PlaybackBookmark(op.EntityId,SyncWire.Counter(value.PositionMs,true),SyncWire.Counter(value.DurationMs),value.Completed)));return;
        }
        if(op.Actor.Dataset=="settings"){StoreSyncSetting(tx,"sync.portable","theme",JsonSerializer.Serialize(selected.Payload.GetString()));return;}
        if(op.Actor.Dataset=="sources"){
            var sites=new Dictionary<Guid,SiteState>();var states=new List<RegisterState>();using(var c=SyncCommand("SELECT json FROM sync_registers WHERE dataset='sources' AND entity LIKE 'site:%'",tx)){using var r=c.ExecuteReader();while(r.Read())states.Add(JsonSerializer.Deserialize<RegisterState>(r.GetString(0))!);}
            foreach(var state in states){var head=Operation(state.Preferred,tx)!;var site=SyncValue<PortableSite>(head);if(!site.Deleted)sites[EntityGuid(head)]=new(EntityGuid(head),site.Name,site.Url);}
            if(sites.Count>64)throw new SyncProtocolException("sites-quota");StoreSyncSetting(tx,"media.video","sites.v1",JsonSerializer.Serialize(sites.Values.OrderBy(s=>s.Id)));return;
        }
        using var read=SyncCommand("SELECT json FROM document_state WHERE id=1",tx);var before=read.ExecuteScalar() as string;var catalog=before==null?new DocumentLibrary.State([]):JsonSerializer.Deserialize<DocumentLibrary.State>(before)!;var items=catalog.Items.ToDictionary(i=>i.Id);
        Guid document=op.EntityKind switch{"revision"=>SyncValue<PortableRevision>(op).Document,"bookmark"=>SyncValue<PortableBookmark>(selected).Document,_=>EntityGuid(op)};
        items.TryGetValue(document,out var item);
        if(op.EntityKind=="document"){
            var value=SyncValue<PortableDocument>(selected);var revision=RevisionValue(value.Root);
            if(item==null)item=new(document,1,value.Title,value.Format,revision.Id,[revision],[revision.Id],value.Sections,null,[]);
            else{if(item.Format!=value.Format)throw new SyncProtocolException("document-format-conflict");var existing=item.Revisions.SingleOrDefault(r=>r.Id==revision.Id);if(existing==null||SyncWire.Json(existing)!=SyncWire.Json(revision))throw new SyncProtocolException("document-identity-conflict");item=item with{Title=value.Title,Sections=value.Sections};}
        }else{
            if(item==null)throw new SyncProtocolException("missing-document-parent");
            switch(op.EntityKind){
                case "revision":{
                    var value=SyncValue<PortableRevision>(op);var revision=RevisionValue(value);var old=item.Revisions.SingleOrDefault(r=>r.Id==revision.Id);
                    if(old!=null&&SyncWire.Json(old)!=SyncWire.Json(revision))throw new SyncProtocolException("revision-identity-conflict");
                    if(old==null){if(revision.Parents.Any(p=>!item.Revisions.Any(r=>r.Id==p)))throw new SyncProtocolException("missing-revision-parent");var revisions=item.Revisions.Append(revision).ToArray();item=item with{Revisions=revisions,Heads=revisions.Select(r=>r.Id).Except(revisions.SelectMany(r=>r.Parents)).ToArray()};}break;
                }
                case "preferred":{var id=Guid.ParseExact(selected.Payload.GetString()!,"N");if(!item.Revisions.Any(r=>r.Id==id))throw new SyncProtocolException("missing-revision-parent");item=item with{Preferred=id};break;}
                case "reading":{var position=SyncValue<PortableReading>(selected).Position!;if(!item.Revisions.Any(r=>r.Id==position.Revision)||position.Section>=item.Sections)throw new SyncProtocolException("invalid-reading-position");item=item with{Position=position};break;}
                case "bookmark":{var value=SyncValue<PortableBookmark>(selected);var bookmarks=item.Bookmarks.Where(b=>b.Id!=EntityGuid(op)).ToList();if(!value.Deleted){if(value.Bookmark==null||!item.Revisions.Any(r=>r.Id==value.Bookmark.Position.Revision)||value.Bookmark.Position.Section>=item.Sections)throw new SyncProtocolException("invalid-bookmark");bookmarks.Add(value.Bookmark);}item=item with{Bookmarks=bookmarks.ToArray()};break;}
            }
        }
        items[document]=item! with{Serial=checked(item.Serial+1)};var next=new DocumentLibrary.State(items.Values.OrderBy(i=>i.Id).ToArray());DocumentLibrary.Validate(next);
        using var write=SyncCommand("INSERT INTO document_state VALUES(1,$j,1) ON CONFLICT(id) DO UPDATE SET json=$j,revision=revision+1",tx,("$j",JsonSerializer.Serialize(next)));write.ExecuteNonQuery();
    }
    static PortableRevision Portable(Guid document,DocumentLibrary.Revision r)=>new(document,r.Id,r.Hash,r.Bytes.ToString(CultureInfo.InvariantCulture),r.Parents,r.Created);
    partial void TrackDocumentChanges(SqliteTransaction tx,string? before,string after){
        if(syncDevice==Guid.Empty)return;var previous=before==null?new DocumentLibrary.State([]):JsonSerializer.Deserialize<DocumentLibrary.State>(before)!;var next=JsonSerializer.Deserialize<DocumentLibrary.State>(after)!;
        suppressSyncProjection=true;try{
            foreach(var item in next.Items){var old=previous.Items.SingleOrDefault(i=>i.Id==item.Id);
                if(old==null||old.Title!=item.Title||old.Sections!=item.Sections){var root=item.Revisions.Single(r=>r.Parents.Length==0);Publish(tx,"documents","document",item.Id.ToString("N"),JsonSerializer.SerializeToElement(new PortableDocument(item.Title,item.Format,item.Sections,Portable(item.Id,root))));}
                var revisions=item.Revisions.Where(r=>r.Parents.Length>0&&(old==null||!old.Revisions.Any(o=>o.Id==r.Id))).ToList();var known=(old?.Revisions.Select(r=>r.Id)??item.Revisions.Where(r=>r.Parents.Length==0).Select(r=>r.Id)).ToHashSet();
                while(revisions.Count>0){var ready=revisions.FirstOrDefault(r=>r.Parents.All(known.Contains))??throw new SyncProtocolException("invalid-revision-dag");Publish(tx,"documents","revision",ready.Id.ToString("N"),JsonSerializer.SerializeToElement(Portable(item.Id,ready)));known.Add(ready.Id);revisions.Remove(ready);}
                if(old==null||old.Preferred!=item.Preferred)Publish(tx,"documents","preferred",item.Id.ToString("N"),JsonSerializer.SerializeToElement(item.Preferred.ToString("N")));
                if(item.Position!=null&&item.Position!=old?.Position)Publish(tx,"documents","reading",item.Id.ToString("N"),JsonSerializer.SerializeToElement(new PortableReading(item.Id,item.Position)));
                foreach(var mark in item.Bookmarks)if(old==null||!old.Bookmarks.Contains(mark))Publish(tx,"documents","bookmark",mark.Id.ToString("N"),JsonSerializer.SerializeToElement(new PortableBookmark(item.Id,mark,false)));
                foreach(var mark in old?.Bookmarks??[])if(!item.Bookmarks.Any(m=>m.Id==mark.Id))Publish(tx,"documents","bookmark",mark.Id.ToString("N"),JsonSerializer.SerializeToElement(new PortableBookmark(item.Id,null,true)));
            }
        }finally{suppressSyncProjection=false;}
    }
    partial void SeedSync(SqliteTransaction tx){
        // Existing local projection is the baseline. Seed once per profile, not
        // on every restart (which would incorrectly resolve remote conflicts).
        using var check=SyncCommand("SELECT value FROM host_state WHERE key='sync.seeded'",tx);if(check.ExecuteScalar()!=null)return;
        using var read=SyncCommand("SELECT json FROM document_state WHERE id=1",tx);if(read.ExecuteScalar() is string json)TrackDocumentChanges(tx,null,json);
        var settings=new List<(string Owner,string Key,string Json)>();using(var c=SyncCommand("SELECT owner,key,json FROM settings WHERE owner IN ('playback','media.video')",tx)){using var r=c.ExecuteReader();while(r.Read())settings.Add((r.GetString(0),r.GetString(1),r.GetString(2)));}
        foreach(var setting in settings)TrackPortableSetting(tx,setting.Owner,setting.Key,null,setting.Json);
        using var done=SyncCommand("INSERT INTO host_state VALUES('sync.seeded','1')",tx);done.ExecuteNonQuery();
    }
    void TrackPortableSetting(SqliteTransaction tx,string owner,string key,string? before,string after){
        if(syncDevice==Guid.Empty)return;
        if(owner=="playback"){
            var p=JsonSerializer.Deserialize<PlaybackBookmark>(after)??throw new SyncProtocolException("invalid-playback-position");Publish(tx,"progress","playback",p.Hash,JsonSerializer.SerializeToElement(new PortableProgress(p.PositionMs.ToString(CultureInfo.InvariantCulture),p.DurationMs.ToString(CultureInfo.InvariantCulture),p.Completed)));
        }else if(owner=="media.video"&&key=="sites.v1"){
            var previous=before==null?[]:JsonSerializer.Deserialize<SiteState[]>(before)!;var next=JsonSerializer.Deserialize<SiteState[]>(after)!;
            foreach(var s in next)if(!previous.Contains(s))Publish(tx,"sources","site",s.Id.ToString("N"),JsonSerializer.SerializeToElement(new PortableSite(s.Name,s.Url,false)));
            foreach(var s in previous)if(!next.Any(n=>n.Id==s.Id))Publish(tx,"sources","site",s.Id.ToString("N"),JsonSerializer.SerializeToElement(new PortableSite(s.Name,s.Url,true)));
        }
    }
}

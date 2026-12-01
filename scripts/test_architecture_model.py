"""Executable reference model invariants, not production migration tests."""
from pathlib import Path
import json,sqlite3

ROOT=Path(__file__).resolve().parents[1]

def validate():
    db=sqlite3.connect(':memory:');db.executescript((ROOT/'docs/architecture/schema.sql').read_text(encoding='utf-8'))
    checks={}
    def reject(name,sql,args=()):
        try:db.execute(sql,args)
        except sqlite3.IntegrityError:checks[name]=True;return
        raise AssertionError(name)
    db.execute("INSERT INTO devices VALUES('a','ПК','key-a',NULL,NULL)")
    db.execute("INSERT INTO devices VALUES('b','Телефон','key-b',NULL,NULL)")
    db.execute("INSERT INTO titles VALUES('t','Title',NULL,'{}')")
    reject('foreign_keys',"INSERT INTO episodes VALUES('bad','missing',1,1,'Bad')")
    db.execute("INSERT INTO episodes VALUES('e','t',1,1,'Episode')")
    db.execute("INSERT INTO storage_roots VALUES('r','a','Media','opaque','filesystem','available')")
    db.execute("INSERT INTO assets VALUES('v','video',100,?)",('a'*64,))
    db.execute("INSERT INTO download_jobs(id,root_id,created_at,state) VALUES('j','r',1,'queued')")
    db.execute("INSERT INTO download_files VALUES('j','v',1,100,60,NULL)")
    reject('partial_file_not_ready',"INSERT INTO local_copies VALUES('bad','v','r','partial','ready',60,NULL)")
    reject('partial_job_not_complete',"UPDATE download_jobs SET state='completed' WHERE id='j'")
    reject('job_initial_state',"INSERT INTO download_jobs(id,root_id,created_at,state) VALUES('bad','r',1,'completed')")
    db.execute("INSERT INTO local_copies VALUES('c','v','r','file','ready',100,?)",('a'*64,))
    db.execute("UPDATE download_files SET received_bytes=100,completed_copy_id='c' WHERE job_id='j'")
    db.execute("INSERT INTO assets VALUES('skip','video',50,NULL)")
    db.execute("INSERT INTO download_files VALUES('j','skip',0,50,0,NULL)")
    db.execute("UPDATE download_jobs SET state='completed' WHERE id='j'")
    checks['selected_complete_skipped_zero']=db.execute("SELECT received_bytes FROM download_files WHERE asset_id='skip'").fetchone()==(0,)
    db.execute("INSERT INTO playback_progress VALUES('e',900,1000,0,'o','{}')")
    db.execute("UPDATE playback_progress SET position_ms=100 WHERE episode_id='e'")
    checks['intentional_seek_back']=db.execute('SELECT position_ms FROM playback_progress').fetchone()==(100,)
    db.execute("INSERT INTO documents VALUES('d','Doc','pdf')");db.execute("INSERT INTO documents VALUES('other','Other','pdf')")
    for rev,doc in [('base','d'),('pc','d'),('phone','d'),('foreign','other')]:
        db.execute("INSERT INTO assets VALUES(?,'pdf',10,?)",(rev,'f'*64))
        db.execute('INSERT INTO document_revisions VALUES(?,?,?,?,?,1)',(rev,doc,rev,'f'*64,'a'))
    for rev in ['pc','phone']:
        db.execute("INSERT INTO document_revision_parents VALUES(?,'base')",(rev,));db.execute("INSERT INTO document_heads VALUES('d',?)",(rev,))
    checks['concurrent_pdf_heads_retained']=db.execute("SELECT count(*) FROM document_heads WHERE document_id='d'").fetchone()==(2,)
    reject('no_cross_document_parent',"INSERT INTO document_revision_parents VALUES('pc','foreign')")
    reject('no_revision_cycle',"INSERT INTO document_revision_parents VALUES('base','pc')")
    reject('no_self_parent',"INSERT INTO document_revision_parents VALUES('pc','pc')")
    reject('no_cross_document_head',"INSERT INTO document_heads VALUES('d','foreign')")
    reject('no_cross_document_head_update',"UPDATE document_heads SET revision_id='foreign' WHERE revision_id='pc'")
    reject('revision_immutable',"UPDATE document_revisions SET content_sha256=? WHERE id='pc'",('b'*64,))
    reject('parents_immutable',"UPDATE document_revision_parents SET parent_revision_id='phone' WHERE revision_id='pc'")
    reject('parents_retained',"DELETE FROM document_revision_parents WHERE revision_id='pc'")
    for epoch in ['start-1','start-2']:
        db.execute("INSERT INTO sync_actors VALUES('a',?,'progress')",(epoch,))
        db.execute("INSERT INTO sync_operations VALUES(?,'a',?,'progress',1,'progress','e','{}','{}',?,1)",(epoch,epoch,'c'*64))
    checks['fresh_epochs_allow_counter_one']=db.execute('SELECT count(*) FROM sync_operations').fetchone()==(2,)
    reject('actor_counter_unique',"INSERT INTO sync_operations VALUES('duplicate','a','start-1','progress',1,'progress','e','{}','{}',?,1)",('d'*64,))
    reject('unknown_actor_rejected',"INSERT INTO sync_operations VALUES('unknown','b','bad','progress',1,'progress','e','{}','{}',?,1)",('d'*64,))
    reject('identity_cannot_change',"UPDATE sync_operations SET counter=2 WHERE id='start-1'")
    db.execute("UPDATE sync_operations SET payload_json=NULL WHERE id='start-1'")
    checks['compaction_keeps_hash_identity']=db.execute("SELECT payload_json,payload_sha256 FROM sync_operations WHERE id='start-1'").fetchone()==(None,'c'*64)
    reject('skeleton_retained',"DELETE FROM sync_operations WHERE id='start-1'")
    db.execute("INSERT INTO sync_tombstones VALUES('progress','progress','e','start-2')")
    reject('tombstone_retained',"DELETE FROM sync_tombstones")
    reject('tombstone_immutable',"UPDATE sync_tombstones SET entity_id='other'")
    for principal in ['local','peer-b']:
        db.execute("INSERT INTO command_receipts VALUES('cmd','download',?,'{}',1,?)",('e'*64,principal))
    reject('duplicate_receipt_per_principal',"INSERT INTO command_receipts VALUES('cmd','download',?,'{}',2,'local')",('e'*64,))
    checks['independent_peer_receipts']=db.execute('SELECT count(*) FROM command_receipts').fetchone()==(2,)
    checks['sqlite_integrity']=db.execute('PRAGMA integrity_check').fetchone()==('ok',) and not db.execute('PRAGMA foreign_key_check').fetchall()
    assert all(checks.values()),checks
    result={'passed':True,'checks':checks,'count':len(checks),'scope':'Reference schema invariants only; repositories/migrations are stage3'}
    (ROOT/'validation/stage2-model.json').write_text(json.dumps(result,indent=2)+'\n',encoding='utf-8');return result

if __name__=='__main__':print(json.dumps(validate(),indent=2))

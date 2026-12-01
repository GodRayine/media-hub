-- Stage2 executable reference model, API1. NOT a product migration.
PRAGMA foreign_keys = ON;
BEGIN;
CREATE TABLE devices(id TEXT PRIMARY KEY, name TEXT NOT NULL, public_key TEXT NOT NULL UNIQUE,
  credential_ref TEXT, revoked_at INTEGER);
CREATE TABLE peer_trust(peer_device_id TEXT PRIMARY KEY REFERENCES devices(id),spki_sha256 TEXT NOT NULL CHECK(length(spki_sha256)=64),
 state TEXT NOT NULL CHECK(state IN ('pending-finalization','active','revoked')),transcript_sha256 TEXT NOT NULL CHECK(length(transcript_sha256)=64));
CREATE TABLE peer_grants(peer_device_id TEXT NOT NULL REFERENCES peer_trust(peer_device_id),direction TEXT NOT NULL CHECK(direction IN ('incoming','outgoing')),
 right TEXT NOT NULL,scope TEXT NOT NULL,PRIMARY KEY(peer_device_id,direction,right,scope));
CREATE TABLE modules(id TEXT PRIMARY KEY, version TEXT NOT NULL, kind TEXT NOT NULL CHECK(kind IN ('source','feature')),
  api_major INTEGER NOT NULL CHECK(api_major>0), trust TEXT NOT NULL CHECK(trust IN ('script','trusted-dotnet')),
  permissions_json TEXT NOT NULL CHECK(json_valid(permissions_json)), enabled INTEGER NOT NULL CHECK(enabled IN (0,1)));
CREATE TABLE sources(id TEXT PRIMARY KEY, module_id TEXT NOT NULL REFERENCES modules(id), name TEXT NOT NULL,
  config_json TEXT NOT NULL DEFAULT '{}' CHECK(json_valid(config_json)));
CREATE TABLE titles(id TEXT PRIMARY KEY, name TEXT NOT NULL, original_name TEXT, metadata_json TEXT NOT NULL DEFAULT '{}' CHECK(json_valid(metadata_json)));
CREATE TABLE releases(id TEXT PRIMARY KEY, title_id TEXT NOT NULL REFERENCES titles(id), name TEXT NOT NULL);
CREATE TABLE episodes(id TEXT PRIMARY KEY, title_id TEXT NOT NULL REFERENCES titles(id), season INTEGER CHECK(season>=0),
  ordinal INTEGER NOT NULL CHECK(ordinal>=0), name TEXT NOT NULL, UNIQUE(title_id,season,ordinal));
CREATE TABLE source_links(source_id TEXT NOT NULL REFERENCES sources(id), kind TEXT NOT NULL CHECK(kind IN ('title','release','episode')),
  external_id TEXT NOT NULL, local_id TEXT NOT NULL, PRIMARY KEY(source_id,kind,external_id));
-- source_links.local_id is a tagged reference, validated by repository per kind.
CREATE TABLE assets(id TEXT PRIMARY KEY, kind TEXT NOT NULL CHECK(kind IN ('video','subtitle','pdf','epub','fb2')),
  expected_bytes INTEGER CHECK(expected_bytes>=0), sha256 TEXT CHECK(sha256 IS NULL OR length(sha256)=64));
CREATE TABLE release_variants(id TEXT PRIMARY KEY, release_id TEXT NOT NULL REFERENCES releases(id),
  transport TEXT NOT NULL CHECK(transport IN ('torrent','http','local')), quality TEXT NOT NULL,
  acquisition_ref TEXT NOT NULL);
CREATE TABLE variant_files(variant_id TEXT NOT NULL REFERENCES release_variants(id), file_id TEXT NOT NULL,
  asset_id TEXT NOT NULL REFERENCES assets(id), episode_id TEXT REFERENCES episodes(id), display_name TEXT NOT NULL,
  bytes INTEGER CHECK(bytes>=0), PRIMARY KEY(variant_id,file_id));
CREATE TABLE storage_roots(id TEXT PRIMARY KEY, device_id TEXT NOT NULL REFERENCES devices(id), name TEXT NOT NULL,
  locator TEXT NOT NULL, kind TEXT NOT NULL CHECK(kind IN ('filesystem','saf')),
  access TEXT NOT NULL CHECK(access IN ('available','permission-lost','unavailable')),
  UNIQUE(device_id,locator));
CREATE TABLE local_copies(id TEXT PRIMARY KEY, asset_id TEXT NOT NULL REFERENCES assets(id),
  root_id TEXT NOT NULL REFERENCES storage_roots(id), locator TEXT NOT NULL,
  state TEXT NOT NULL CHECK(state IN ('staging','ready','missing')),
  bytes INTEGER NOT NULL CHECK(bytes>=0), sha256 TEXT CHECK(sha256 IS NULL OR length(sha256)=64),
  CHECK(state!='ready' OR sha256 IS NOT NULL), UNIQUE(root_id,locator));
CREATE INDEX ix_copies_asset ON local_copies(asset_id,state);
CREATE TABLE download_jobs(id TEXT PRIMARY KEY, variant_id TEXT REFERENCES release_variants(id),
  root_id TEXT NOT NULL REFERENCES storage_roots(id), created_at INTEGER NOT NULL,
  state TEXT NOT NULL CHECK(state IN ('queued','resolving','downloading','finalizing','completed','pausing','paused',
    'waiting-network','waiting-storage','failed','cancelling','cancelled')),
  attempt INTEGER NOT NULL DEFAULT 0 CHECK(attempt>=0), resume_ref TEXT, error_code TEXT);
CREATE TABLE download_files(job_id TEXT NOT NULL REFERENCES download_jobs(id), asset_id TEXT NOT NULL REFERENCES assets(id),
  selected INTEGER NOT NULL CHECK(selected IN (0,1)), expected_bytes INTEGER CHECK(expected_bytes>=0),
  received_bytes INTEGER NOT NULL DEFAULT 0 CHECK(received_bytes>=0), completed_copy_id TEXT REFERENCES local_copies(id),
  PRIMARY KEY(job_id,asset_id), CHECK(expected_bytes IS NULL OR received_bytes<=expected_bytes));
CREATE TRIGGER guard_completed_job BEFORE UPDATE OF state ON download_jobs WHEN NEW.state='completed'
BEGIN
  SELECT CASE WHEN NOT EXISTS(SELECT 1 FROM download_files WHERE job_id=NEW.id AND selected=1)
    OR EXISTS(SELECT 1 FROM download_files f LEFT JOIN local_copies c ON c.id=f.completed_copy_id
      WHERE f.job_id=NEW.id AND f.selected=1 AND (c.id IS NULL OR c.state!='ready' OR c.asset_id!=f.asset_id OR c.root_id!=NEW.root_id
        OR (f.expected_bytes IS NOT NULL AND c.bytes!=f.expected_bytes)))
    THEN RAISE(ABORT,'selected files must have complete ready copies') END;
END;
CREATE TRIGGER guard_initial_job BEFORE INSERT ON download_jobs WHEN NEW.state!='queued'
BEGIN SELECT RAISE(ABORT,'new jobs must start queued'); END;
CREATE TABLE playback_progress(episode_id TEXT PRIMARY KEY REFERENCES episodes(id), position_ms INTEGER NOT NULL CHECK(position_ms>=0),
  duration_ms INTEGER CHECK(duration_ms>=0), watched INTEGER NOT NULL CHECK(watched IN (0,1)),
  operation_id TEXT NOT NULL, causal_json TEXT NOT NULL CHECK(json_valid(causal_json)),
  CHECK(duration_ms IS NULL OR position_ms<=duration_ms));
CREATE TABLE documents(id TEXT PRIMARY KEY, title TEXT NOT NULL, format TEXT NOT NULL CHECK(format IN ('pdf','epub','fb2')));
CREATE TABLE document_revisions(id TEXT PRIMARY KEY, document_id TEXT NOT NULL REFERENCES documents(id),
  asset_id TEXT NOT NULL REFERENCES assets(id), content_sha256 TEXT NOT NULL CHECK(length(content_sha256)=64),
  author_device_id TEXT NOT NULL REFERENCES devices(id), created_at INTEGER NOT NULL);
CREATE TABLE document_revision_parents(revision_id TEXT NOT NULL REFERENCES document_revisions(id),
  parent_revision_id TEXT NOT NULL REFERENCES document_revisions(id),
  PRIMARY KEY(revision_id,parent_revision_id), CHECK(revision_id!=parent_revision_id));
CREATE TABLE document_heads(document_id TEXT NOT NULL REFERENCES documents(id), revision_id TEXT NOT NULL REFERENCES document_revisions(id),
  PRIMARY KEY(document_id,revision_id));
CREATE TRIGGER revision_parent_same_document BEFORE INSERT ON document_revision_parents
BEGIN
 SELECT CASE WHEN (SELECT document_id FROM document_revisions WHERE id=NEW.revision_id)
  != (SELECT document_id FROM document_revisions WHERE id=NEW.parent_revision_id)
 THEN RAISE(ABORT,'revision parent must belong to same document') END;
 SELECT CASE WHEN EXISTS(WITH RECURSIVE ancestors(id) AS (
  SELECT NEW.parent_revision_id UNION
  SELECT p.parent_revision_id FROM document_revision_parents p JOIN ancestors a ON p.revision_id=a.id)
  SELECT 1 FROM ancestors WHERE id=NEW.revision_id)
 THEN RAISE(ABORT,'revision graph must be acyclic') END;
END;
CREATE TRIGGER revision_parent_immutable BEFORE UPDATE ON document_revision_parents
BEGIN SELECT RAISE(ABORT,'revision parent is immutable'); END;
CREATE TRIGGER revision_parent_no_delete BEFORE DELETE ON document_revision_parents
BEGIN SELECT RAISE(ABORT,'revision parent history retained'); END;
CREATE TRIGGER revision_immutable BEFORE UPDATE ON document_revisions
BEGIN SELECT RAISE(ABORT,'revision is immutable'); END;
CREATE TRIGGER head_same_document BEFORE INSERT ON document_heads
WHEN (SELECT document_id FROM document_revisions WHERE id=NEW.revision_id)!=NEW.document_id
BEGIN SELECT RAISE(ABORT,'head must belong to same document'); END;
CREATE TRIGGER head_update_same_document BEFORE UPDATE ON document_heads
WHEN (SELECT document_id FROM document_revisions WHERE id=NEW.revision_id)!=NEW.document_id
BEGIN SELECT RAISE(ABORT,'head must belong to same document'); END;
CREATE TABLE bookmarks(id TEXT PRIMARY KEY, document_id TEXT NOT NULL REFERENCES documents(id),
  revision_id TEXT NOT NULL REFERENCES document_revisions(id), label TEXT NOT NULL,
  locator_json TEXT NOT NULL CHECK(json_valid(locator_json)));
CREATE TABLE settings(key TEXT PRIMARY KEY, value_json TEXT NOT NULL CHECK(json_valid(value_json)),
  portable INTEGER NOT NULL CHECK(portable IN (0,1)), operation_id TEXT);
CREATE TABLE sync_actors(origin_device_id TEXT NOT NULL REFERENCES devices(id),epoch TEXT NOT NULL,
  dataset TEXT NOT NULL CHECK(dataset IN ('progress','documents','settings','sources')),
  PRIMARY KEY(origin_device_id,epoch,dataset));
CREATE TABLE sync_operations(id TEXT PRIMARY KEY, origin_device_id TEXT NOT NULL,
  epoch TEXT NOT NULL,dataset TEXT NOT NULL,
  counter INTEGER NOT NULL CHECK(counter>0), entity_kind TEXT NOT NULL, entity_id TEXT NOT NULL,
  context_json TEXT NOT NULL CHECK(json_valid(context_json)), payload_json TEXT CHECK(payload_json IS NULL OR json_valid(payload_json)),
  payload_sha256 TEXT NOT NULL CHECK(length(payload_sha256)=64), created_at INTEGER NOT NULL,
  FOREIGN KEY(origin_device_id,epoch,dataset) REFERENCES sync_actors(origin_device_id,epoch,dataset),
  UNIQUE(origin_device_id,epoch,dataset,counter));
CREATE TABLE sync_tombstones(dataset TEXT NOT NULL,entity_kind TEXT NOT NULL,entity_id TEXT NOT NULL,
  operation_id TEXT NOT NULL REFERENCES sync_operations(id),PRIMARY KEY(dataset,entity_kind,entity_id,operation_id));
CREATE TRIGGER sync_identity_immutable BEFORE UPDATE ON sync_operations
WHEN NEW.id!=OLD.id OR NEW.origin_device_id!=OLD.origin_device_id OR NEW.epoch!=OLD.epoch
 OR NEW.dataset!=OLD.dataset OR NEW.counter!=OLD.counter OR NEW.entity_kind!=OLD.entity_kind
 OR NEW.entity_id!=OLD.entity_id OR NEW.context_json!=OLD.context_json OR NEW.payload_sha256!=OLD.payload_sha256
 OR NEW.created_at!=OLD.created_at OR NEW.payload_json IS NOT NULL
BEGIN SELECT RAISE(ABORT,'sync identity immutable; only payload compaction allowed'); END;
CREATE TRIGGER sync_identity_retained BEFORE DELETE ON sync_operations
BEGIN SELECT RAISE(ABORT,'sync operation identity retained in v1'); END;
CREATE TRIGGER tombstone_retained BEFORE DELETE ON sync_tombstones
BEGIN SELECT RAISE(ABORT,'tombstones retained in v1'); END;
CREATE TRIGGER tombstone_immutable BEFORE UPDATE ON sync_tombstones
BEGIN SELECT RAISE(ABORT,'tombstones immutable in v1'); END;
CREATE TABLE peer_cursors(peer_device_id TEXT NOT NULL REFERENCES devices(id),dataset TEXT NOT NULL,
  acknowledged_json TEXT NOT NULL CHECK(json_valid(acknowledged_json)),PRIMARY KEY(peer_device_id,dataset));
CREATE TABLE command_receipts(command_id TEXT NOT NULL, operation_kind TEXT NOT NULL,
  payload_sha256 TEXT NOT NULL CHECK(length(payload_sha256)=64), result_json TEXT NOT NULL CHECK(json_valid(result_json)), created_at INTEGER NOT NULL,
  principal_id TEXT NOT NULL DEFAULT 'local',PRIMARY KEY(principal_id,command_id));
COMMIT;

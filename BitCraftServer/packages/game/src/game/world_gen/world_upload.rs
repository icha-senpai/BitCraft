use std::{collections::VecDeque, time::Duration};

use bitcraft_macro::shared_table_reducer;
use spacetimedb::{log, ReducerContext, ScheduleAt, SpacetimeType, Table};

use super::resources_log::{resources_log, ResourcesLog};
use crate::game::{
    coordinates::{ChunkCoordinates, SmallHexTile},
    dimensions,
    handlers::authentication::has_role,
    location_cache::{location_cache, HerdSpawnBounds, LocationCache},
    terrain_chunk::TerrainChunkCache,
};
use crate::messages::{
    authentication::Role,
    components::{HerdState, LocationState},
    generic::{config, region_control_info, world_region_state, RegionControlInfo, WorldRegionState},
};
use crate::{agents, enemy_ai_params_desc, herd_state, location_state, parameters_desc, terrain_chunk_state};

const JOB_ID: u8 = 0;
const CHUNKS_PER_BATCH: u32 = 128;
// Each attempt samples up to 200 tiles and scores them against earlier placements.
const HERDS_PER_BATCH: u32 = 16;
const BATCH_DELAY: Duration = Duration::from_millis(25);

#[derive(SpacetimeType, Clone, Copy, Debug, PartialEq, Eq)]
pub enum WorldUploadPhase {
    ScanningTerrain,
    CachingRuins,
    PlacingHerds,
    Activating,
    Ready,
}

/// Only progress is public; the working cache and scheduled work are private.
#[spacetimedb::table(accessor = world_upload_status, public)]
pub struct WorldUploadStatus {
    #[primary_key]
    pub id: u8,
    pub phase: WorldUploadPhase,
    pub processed: u32,
    pub total: u32,
    pub error: Option<String>,
}

impl WorldUploadStatus {
    fn set_phase(&mut self, phase: WorldUploadPhase, total: u32) {
        self.phase = phase;
        self.processed = 0;
        self.total = total;
    }
}

#[derive(SpacetimeType)]
struct HerdGroup {
    biome: u8,
    desc_id: i32,
    remaining: u32,
}

#[spacetimedb::table(accessor = world_upload_job)]
struct WorldUploadJob {
    #[primary_key]
    id: u8,
    timer_id: u64,
    // Only retained during the terrain and ruin scans. Herd batches must not
    // rewrite the potentially large player spawn list.
    cache: Option<LocationCache>,
    bounds: Option<HerdSpawnBounds>,
    groups: Vec<HerdGroup>,
    placed_herds: Vec<SmallHexTile>,
}

#[spacetimedb::table(accessor = world_upload_timer, scheduled(finalize_world_upload, at = scheduled_at))]
struct WorldUploadTimer {
    #[primary_key]
    #[auto_inc]
    scheduled_id: u64,
    scheduled_at: ScheduleAt,
}

fn schedule(ctx: &ReducerContext) -> u64 {
    ctx.db
        .world_upload_timer()
        .insert(WorldUploadTimer {
            scheduled_id: 0,
            scheduled_at: ScheduleAt::Time(ctx.timestamp + BATCH_DELAY),
        })
        .scheduled_id
}

pub(crate) fn enqueue(ctx: &ReducerContext, log: ResourcesLog) -> Result<(), String> {
    if ctx.db.world_upload_status().id().find(JOB_ID).is_some() {
        // Repeated requests must never restart already committed batches.
        return Ok(());
    }
    if ctx.db.resources_log().version().find(0).is_some() {
        return Err("World already loaded".into());
    }
    let region = region(ctx)?;
    let total = chunk_count(&region);
    if log.version != 0
        || total == 0
        || log.world_width != u64::from(region.region_width_chunks)
        || log.world_height != u64::from(region.region_height_chunks)
    {
        return Err("Resource log version or dimensions do not match the region".into());
    }
    let uploaded = ctx.db.terrain_chunk_state().dimension().filter(dimensions::OVERWORLD).count();
    if uploaded != total as usize {
        return Err(format!("Expected {total} overworld chunks, found {uploaded}"));
    }
    if ctx.db.parameters_desc().version().find(0).is_none() {
        return Err("Upload static parameters before finalizing the world".into());
    }
    if ctx.db.location_cache().version().find(0).is_some() {
        return Err("A location cache already exists for this world".into());
    }

    // The resource row seals the terrain upload. Region readiness and agents
    // are separate: neither can advertise this world until activation.
    ctx.db.resources_log().try_insert(log).map_err(|err| err.to_string())?;
    let mut settings = ctx.db.config().version().find(0).ok_or("Missing region configuration")?;
    settings.agents_enabled = false;
    ctx.db.config().version().update(settings);
    if let Some(mut control) = ctx.db.region_control_info().region_id().find(region.region_index) {
        if control.initialized {
            control.initialized = false;
            RegionControlInfo::update_shared(ctx, control, crate::inter_module::InterModuleDestination::GlobalAndAllOtherRegions);
        }
    }
    ctx.db.world_upload_status().insert(WorldUploadStatus {
        id: JOB_ID,
        phase: WorldUploadPhase::ScanningTerrain,
        processed: 0,
        total,
        error: None,
    });
    ctx.db.world_upload_job().insert(WorldUploadJob {
        id: JOB_ID,
        timer_id: schedule(ctx),
        cache: Some(LocationCache::new()),
        bounds: None,
        groups: Vec::new(),
        placed_herds: Vec::new(),
    });
    log::info!("Queued world finalization for {total} chunks");
    Ok(())
}

/// Re-arm a stalled one-shot timer without re-uploading terrain or replaying batches.
#[spacetimedb::reducer]
pub fn resume_world_upload(ctx: &ReducerContext) -> Result<(), String> {
    if !has_role(ctx, &ctx.sender(), Role::Admin) {
        return Err("Invalid permissions".into());
    }
    let mut status = ctx
        .db
        .world_upload_status()
        .id()
        .find(JOB_ID)
        .ok_or("No uploaded world to resume")?;
    if status.phase == WorldUploadPhase::Ready {
        return Ok(());
    }
    let mut job = ctx
        .db
        .world_upload_job()
        .id()
        .find(JOB_ID)
        .ok_or("Missing world finalization checkpoint")?;
    ctx.db.world_upload_timer().clear();
    job.timer_id = schedule(ctx);
    status.error = None;
    ctx.db.world_upload_job().id().update(job);
    ctx.db.world_upload_status().id().update(status);
    Ok(())
}

pub(crate) fn clear(ctx: &ReducerContext) {
    ctx.db.world_upload_timer().clear();
    ctx.db.world_upload_job().id().delete(JOB_ID);
    ctx.db.world_upload_status().id().delete(JOB_ID);
}

#[spacetimedb::reducer]
#[shared_table_reducer]
fn finalize_world_upload(ctx: &ReducerContext, timer: WorldUploadTimer) -> Result<(), String> {
    if ctx.sender() != ctx.database_identity() {
        return Err("World upload batches can only be run by the scheduler".into());
    }
    let Some(mut job) = ctx.db.world_upload_job().id().find(JOB_ID) else {
        return Ok(());
    };
    if job.timer_id != timer.scheduled_id {
        return Ok(());
    }
    let mut status = ctx
        .db
        .world_upload_status()
        .id()
        .find(JOB_ID)
        .ok_or("Missing world upload status")?;
    let stage = status.phase;
    // Do not persist the modified checkpoint on error. A retry starts from
    // the last committed batch, not a partially updated in-memory cache.
    if let Err(err) = run_batch(ctx, &mut job, &mut status) {
        log::error!("World finalization paused during {stage:?}: {err}");
        status.error = Some(err);
        ctx.db.world_upload_status().id().update(status);
        return Ok(());
    }
    if status.phase == WorldUploadPhase::Ready {
        ctx.db.world_upload_job().id().delete(JOB_ID);
    } else {
        job.timer_id = schedule(ctx);
        ctx.db.world_upload_job().id().update(job);
    }
    ctx.db.world_upload_status().id().update(status);
    Ok(())
}

fn region(ctx: &ReducerContext) -> Result<WorldRegionState, String> {
    ctx.db
        .world_region_state()
        .id()
        .find(0)
        .ok_or_else(|| "Region not initialized".into())
}

fn chunk_count(region: &WorldRegionState) -> u32 {
    u32::from(region.region_width_chunks) * u32::from(region.region_height_chunks)
}

fn chunk_at(region: &WorldRegionState, offset: u32) -> ChunkCoordinates {
    let width = u32::from(region.region_width_chunks);
    ChunkCoordinates {
        x: i32::from(region.region_min_chunk_x) + (offset % width) as i32,
        z: i32::from(region.region_min_chunk_z) + (offset / width) as i32,
        dimension: dimensions::OVERWORLD,
    }
}

fn run_batch(ctx: &ReducerContext, job: &mut WorldUploadJob, status: &mut WorldUploadStatus) -> Result<(), String> {
    match status.phase {
        WorldUploadPhase::ScanningTerrain => {
            let region = region(ctx)?;
            let cache = job.cache.as_mut().ok_or("Missing terrain scan checkpoint")?;
            let end = status.processed.saturating_add(CHUNKS_PER_BATCH).min(status.total);
            for offset in status.processed..end {
                let coords = chunk_at(&region, offset);
                let chunk = ctx
                    .db
                    .terrain_chunk_state()
                    .chunk_index()
                    .find(coords.chunk_index())
                    .filter(|c| c.chunk_x == coords.x && c.chunk_z == coords.z && c.dimension == coords.dimension)
                    .ok_or_else(|| format!("Missing overworld chunk ({}, {})", coords.x, coords.z))?;
                cache.scan_chunk(&chunk);
            }
            status.processed = end;
            if end == status.total {
                cache.finish_terrain_scan();
                status.set_phase(WorldUploadPhase::CachingRuins, 0);
            }
        }
        WorldUploadPhase::CachingRuins => {
            let mut cache = job.cache.take().ok_or("Missing completed terrain scan")?;
            cache.collect_ruins(ctx)?;
            job.bounds = Some(cache.herd_spawn_bounds());
            // Plan all groups before placing any, so later batches do not
            // mistake newly inserted herds for pre-existing authored herds.
            for desc in ctx.db.enemy_ai_params_desc().iter() {
                let biome = desc.biome as u8;
                let remaining = (cache.biome_chunks[usize::from(biome)] * desc.herds_per_chunk).ceil() as u32;
                if remaining > 0 && ctx.db.herd_state().enemy_ai_params_desc_id().filter(desc.id).next().is_none() {
                    job.groups.push(HerdGroup {
                        biome,
                        desc_id: desc.id,
                        remaining,
                    });
                }
            }
            job.groups.sort_unstable_by_key(|group| (group.biome, group.desc_id));
            let total = job
                .groups
                .iter()
                .try_fold(0u32, |sum, group| sum.checked_add(group.remaining))
                .ok_or("Too many herd placement attempts")?;
            ctx.db.location_cache().try_insert(cache).map_err(|err| err.to_string())?;
            status.set_phase(WorldUploadPhase::PlacingHerds, total);
        }
        WorldUploadPhase::PlacingHerds => {
            let bounds = job.bounds.ok_or("Missing herd placement bounds")?;
            let mut terrain = TerrainChunkCache::empty();
            let mut groups = VecDeque::from(std::mem::take(&mut job.groups));
            for _ in 0..HERDS_PER_BATCH {
                let Some(group) = groups.front_mut() else { break };
                if let Some(tile) = bounds.choose_location(ctx, &mut terrain, group.biome, &job.placed_herds) {
                    let herd = ctx.db.herd_state().insert(HerdState::new(ctx, group.desc_id));
                    ctx.db.location_state().insert(LocationState::new(herd.entity_id, tile.into()));
                    job.placed_herds.push(tile);
                }
                status.processed += 1;
                group.remaining -= 1;
                if group.remaining == 0 {
                    groups.pop_front();
                }
            }
            job.groups = groups.into();
            if job.groups.is_empty() {
                log::info!("Placed {} herds in {} attempts", job.placed_herds.len(), status.total);
                status.set_phase(WorldUploadPhase::Activating, 0);
            }
        }
        WorldUploadPhase::Activating => activate(ctx, status)?,
        WorldUploadPhase::Ready => (),
    }
    Ok(())
}

fn activate(ctx: &ReducerContext, status: &mut WorldUploadStatus) -> Result<(), String> {
    let region_id = region(ctx)?.region_index;
    let mut settings = ctx.db.config().version().find(0).ok_or("Missing region configuration")?;
    if ctx.db.parameters_desc().version().find(0).is_none() {
        return Err("Missing static parameters required to start agents".into());
    }
    ResourcesLog::populate_single_resource_chunks_info(ctx);
    agents::init(ctx);
    settings.agents_enabled = true;
    let is_dev = settings.env == "dev";
    ctx.db.config().version().update(settings);

    let destination = crate::inter_module::InterModuleDestination::GlobalAndAllOtherRegions;
    if let Some(mut control) = ctx.db.region_control_info().region_id().find(region_id) {
        control.initialized = true;
        RegionControlInfo::update_shared(ctx, control, destination);
    } else {
        RegionControlInfo::insert_shared(
            ctx,
            RegionControlInfo {
                region_id,
                initialized: true,
                allow_players: is_dev,
                allow_player_spawns: is_dev,
            },
            destination,
        );
    }
    status.set_phase(WorldUploadPhase::Ready, 0);
    log::info!("World generated");
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn terrain_cursor_visits_rectangle_from_region_origin() {
        let region = WorldRegionState {
            id: 0,
            region_min_chunk_x: 9,
            region_min_chunk_z: 12,
            region_width_chunks: 3,
            region_height_chunks: 2,
            region_index: 4,
            region_count: 4,
            region_count_sqrt: 2,
        };
        let coords: Vec<_> = (0..chunk_count(&region))
            .map(|i| {
                let chunk = chunk_at(&region, i);
                assert_eq!(chunk.dimension, dimensions::OVERWORLD);
                (chunk.x, chunk.z)
            })
            .collect();
        assert_eq!(coords, [(9, 12), (10, 12), (11, 12), (9, 13), (10, 13), (11, 13)]);
    }
}

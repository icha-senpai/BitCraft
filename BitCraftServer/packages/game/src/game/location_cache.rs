use super::terrain_chunk::TerrainChunkCache;
use crate::game::world_gen::world_definition::{TERRAIN_CHUNK_HEIGHT, TERRAIN_CHUNK_WIDTH};
use crate::game::{coordinates::*, dimensions, game_state};
use crate::messages::components::{Biome, TerrainChunkState};
use crate::messages::static_data::BuildingSpawnType;
use crate::{building_desc, building_spawn_desc, building_state, enemy_ai_params_desc, herd_state, location_state, HerdState};
use spacetimedb::rand::Rng;
use spacetimedb::SpacetimeType;
use spacetimedb::{log, ReducerContext, Table};
use strum::IntoEnumIterator;

#[derive(SpacetimeType, Clone, Copy, Debug)]
pub struct RuinsEntityValuePair {
    pub entity_id: u64,
    pub coordinates: SmallHexTile,
}

#[spacetimedb::table(accessor = location_cache)]
pub struct LocationCache {
    #[primary_key]
    pub version: i32,

    pub trading_post_locations: Vec<SmallHexTile>,
    pub all_ruins: Vec<RuinsEntityValuePair>,
    pub traveler_ruins: Vec<RuinsEntityValuePair>,
    pub spawn_locations: Vec<SmallHexTile>,
    // pub enemy_spawn_locations: Vec<Vec<HexCoordinates>>,
    pub biome_chunks: Vec<f32>,
    pub region_max_x: i32,
    pub region_max_z: i32,
    pub region_min_x: i32,
    pub region_min_z: i32,
}

impl LocationCache {
    pub(crate) fn new() -> LocationCache {
        LocationCache {
            version: 0,
            trading_post_locations: Vec::new(),
            all_ruins: Vec::new(),
            traveler_ruins: Vec::new(),
            spawn_locations: Vec::new(),
            biome_chunks: vec![0.0; Biome::iter().count()],
            // enemy_spawn_locations: Vec::new(),
            region_max_x: 0,
            region_max_z: 0,
            region_min_x: i32::MAX,
            region_min_z: i32::MAX,
        }
    }

    pub fn get_herd_stubs(&self, ctx: &ReducerContext, biome: Biome, biome_chunk_size: f32) -> Vec<HerdState> {
        let mut herds = Vec::new();
        for param in ctx.db.enemy_ai_params_desc().iter() {
            // only generate new herds or herds that have been cleared by admin reducer
            if ctx.db.herd_state().enemy_ai_params_desc_id().filter(param.id).next().is_some() {
                continue;
            }
            // DAB Note: filter_by_enum isn't supported
            if param.biome == biome {
                let num_herds = f32::ceil(biome_chunk_size * param.herds_per_chunk) as i32;
                for _ in 0..num_herds {
                    herds.push(HerdState::new(ctx, param.id));
                }
            }
        }
        herds
    }

    pub(crate) fn herd_spawn_bounds(&self) -> HerdSpawnBounds {
        HerdSpawnBounds {
            min_x: self.region_min_x * 3,
            min_z: self.region_min_z * 3,
            max_x: self.region_max_x * 3,
            max_z: self.region_max_z * 3,
        }
    }

    pub fn build_enemy_spawn_locations(&mut self, ctx: &ReducerContext, terrain_cache: &mut TerrainChunkCache) {
        let mut locations: Vec<SmallHexTile> = Vec::new();

        for biome in 0..self.biome_chunks.len() {
            let biome_enum = Biome::to_enum(biome as u8);
            log::info!("Biome {:?} : {} chunks detected.", biome_enum, self.biome_chunks[biome]);

            let mut herd_stubs = self.get_herd_stubs(ctx, biome_enum, self.biome_chunks[biome]);

            while !herd_stubs.is_empty() {
                let chosen = self
                    .herd_spawn_bounds()
                    .choose_location(ctx, terrain_cache, biome as u8, &locations);
                match chosen {
                    Some(coord) => {
                        locations.push(coord);
                        let herd = herd_stubs.remove(0);
                        let herd_entity_id = herd.entity_id;
                        if let Err(err) = ctx.db.herd_state().try_insert(herd) {
                            log::error!("{}", err);
                        }
                        game_state::insert_location(ctx, herd_entity_id, coord.into());
                    }
                    None => {
                        let herd = herd_stubs.remove(0);
                        log::warn!(
                            "Unable to find a suitable location to generate a EnemyAIParams {:?} herd",
                            herd.enemy_ai_params_desc_id
                        );
                    }
                }
            }
        }

        let count: usize = ctx.db.herd_state().iter().count();
        log::info!("Generated {} herd locations.", count);
    }

    fn get_traveler_ruins_ids(&self, ctx: &ReducerContext) -> Vec<i32> {
        // get all ruins with a traveler
        // NOTE: We do not support more than 1 traveler per ruin
        ctx.db
            .building_spawn_desc()
            .iter()
            .filter(|bs| bs.spawn_type == BuildingSpawnType::TravelerCamp)
            .map(|bs| bs.building_id)
            .collect()
    }

    fn get_all_ruins_ids(&self, ctx: &ReducerContext) -> Vec<i32> {
        let mut ruins: Vec<i32> = ctx
            .db
            .building_desc()
            .iter()
            .filter_map(|b| if b.is_ruins { Some(b.id) } else { None })
            .collect();
        ruins.sort();
        ruins.dedup();
        ruins
    }

    pub(crate) fn collect_ruins(&mut self, ctx: &ReducerContext) -> Result<(), String> {
        let ruin_ids = self.get_all_ruins_ids(ctx);
        let traveler_ids = self.get_traveler_ruins_ids(ctx);
        let ids: std::collections::BTreeSet<_> = ruin_ids.iter().chain(&traveler_ids).copied().collect();
        for id in ids {
            let is_ruin = ruin_ids.binary_search(&id).is_ok();
            let is_traveler = traveler_ids.contains(&id);
            for building in ctx.db.building_state().building_description_id().filter(id) {
                let coordinates = ctx
                    .db
                    .location_state()
                    .entity_id()
                    .find(building.entity_id)
                    .ok_or_else(|| format!("Ruin {} has no location", building.entity_id))?
                    .coordinates();
                let ruin = RuinsEntityValuePair {
                    entity_id: building.entity_id,
                    coordinates,
                };
                if is_ruin {
                    self.all_ruins.push(ruin);
                }
                if is_traveler && coordinates.dimension == dimensions::OVERWORLD {
                    self.traveler_ruins.push(ruin);
                }
            }
        }
        // Keep the cache ordered by entity, independent of which description found a ruin.
        self.all_ruins.sort_unstable_by_key(|ruin| ruin.entity_id);
        self.traveler_ruins.sort_unstable_by_key(|ruin| ruin.entity_id);
        Ok(())
    }

    pub(crate) fn scan_chunk(&mut self, chunk: &TerrainChunkState) {
        for cell in chunk.local_iter(dimensions::OVERWORLD) {
            if cell.zoning_type == 1 && !cell.is_submerged() {
                self.spawn_locations.push(cell.coordinates().center_small_tile());
            }
            self.region_max_x = self.region_max_x.max(cell.x);
            self.region_max_z = self.region_max_z.max(cell.z);
            self.region_min_x = self.region_min_x.min(cell.x);
            self.region_min_z = self.region_min_z.min(cell.z);
            self.biome_chunks[cell.biome() as usize] += 1.0;
        }
    }

    pub(crate) fn finish_terrain_scan(&mut self) {
        for chunk_size in &mut self.biome_chunks {
            *chunk_size /= (TERRAIN_CHUNK_HEIGHT * TERRAIN_CHUNK_WIDTH) as f32;
        }
        self.region_max_x += 1;
        self.region_max_z += 1;
        log::info!("Starting location count {}", self.spawn_locations.len());
    }

    pub fn build(ctx: &ReducerContext) {
        let mut cache = LocationCache::new();
        let mut terrain_cache = TerrainChunkCache::fetch(ctx);
        for chunk in terrain_cache.iter_cached_values() {
            cache.scan_chunk(chunk);
        }
        cache.finish_terrain_scan();

        if cache.region_max_x == 1 && cache.region_max_z == 1 {
            log::info!("No world loaded, not building enemy spawn location cache.");
        } else {
            log::debug!("Started building enemy spawn location cache");
            cache.build_enemy_spawn_locations(ctx, &mut terrain_cache);
            log::debug!("Done building enemy spawn location cache");
        }

        cache.collect_ruins(ctx).expect("Failed to cache ruins");

        if ctx.db.location_cache().try_insert(cache).is_err() {
            log::error!("Failed to insert location cache");
        }
    }
}

#[derive(SpacetimeType, Clone, Copy)]
pub(crate) struct HerdSpawnBounds {
    min_x: i32,
    min_z: i32,
    max_x: i32,
    max_z: i32,
}

impl HerdSpawnBounds {
    pub(crate) fn choose_location(
        &self,
        ctx: &ReducerContext,
        terrain: &mut TerrainChunkCache,
        biome: u8,
        placed: &[SmallHexTile],
    ) -> Option<SmallHexTile> {
        let mut chosen = None;
        let mut best_distance = 0;
        for _ in 0..200 {
            let sample = SmallHexTile::from(OffsetCoordinatesSmall {
                x: ctx.rng().gen_range(self.min_x..self.max_x),
                z: ctx.rng().gen_range(self.min_z..self.max_z),
                dimension: dimensions::OVERWORLD,
            });
            if !terrain
                .get_terrain_cell(ctx, &sample.parent_large_tile())
                .is_some_and(|cell| !cell.is_submerged() && cell.biome() == i32::from(biome))
            {
                continue;
            }

            let mut nearest = i32::MAX;
            for other in placed {
                nearest = nearest.min(sample.distance_to(*other));
                if nearest <= best_distance {
                    break;
                }
            }
            if nearest > best_distance {
                best_distance = nearest;
                chosen = Some(sample);
            }
        }
        chosen
    }
}

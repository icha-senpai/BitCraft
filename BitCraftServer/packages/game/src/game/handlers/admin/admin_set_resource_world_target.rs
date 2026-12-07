use spacetimedb::{log, ReducerContext};

use crate::{
    game::{
        handlers::authentication::has_role,
        world_gen::resources_log::{resources_log, single_resource_clump_info},
    },
    messages::{authentication::Role, components::Biome},
    unwrap_or_err,
};

#[spacetimedb::reducer]
pub fn admin_set_resource_world_target(ctx: &ReducerContext, resource_id: i32, world_target: i32) -> Result<(), String> {
    if !has_role(ctx, &ctx.sender(), Role::Admin) {
        return Err("Unauthorized".into());
    }

    let mut resources_log = unwrap_or_err!(ctx.db.resources_log().version().find(0), "Failed to get resources log");

    for resource_info in resources_log.resources.iter_mut() {
        if resource_info.resource_id == resource_id {
            log::info!(
                "Updating world_target for resource_id {} from {} to {}",
                resource_id,
                resource_info.world_target,
                world_target
            );

            resource_info.world_target = world_target;
            ctx.db.resources_log().version().update(resources_log);
            break;
        }
    }

    Ok(())
}

#[spacetimedb::reducer]
pub fn admin_replace_resource_clump_biome(ctx: &ReducerContext, clump_id: i32, from: Biome, to: Biome) -> Result<(), String> {
    if !has_role(ctx, &ctx.sender(), Role::Admin) {
        return Err("Unauthorized".into());
    }
    if from == to {
        return Err("Choose a different destination biome".into());
    }

    let mut log = unwrap_or_err!(ctx.db.resources_log().version().find(0), "Failed to get resources log");
    let clump = log
        .resource_clumps
        .iter_mut()
        .find(|clump| clump.clump_id == clump_id)
        .ok_or("Resource clump not found")?;
    let source = clump.spawn_info.iter().position(|info| info.biome_index == from as u64);
    let destination_exists = clump.spawn_info.iter().any(|info| info.biome_index == to as u64);
    match (source, destination_exists) {
        (Some(index), false) => clump.spawn_info[index].biome_index = to as u64,
        (None, true) => return Ok(()),
        (Some(_), true) => return Err("Resource clump already has a destination biome rule".into()),
        (None, false) => return Err("Resource clump has no source biome rule".into()),
    }

    // Individual respawns read the cached clump; region-wide regeneration reads the log.
    if let Some(mut cached) = ctx.db.single_resource_clump_info().clump_id().find(clump_id) {
        cached.resource_clump_info = clump.clone();
        ctx.db.single_resource_clump_info().clump_id().update(cached);
    }
    ctx.db.resources_log().version().update(log);
    Ok(())
}

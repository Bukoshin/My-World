// R2 (issue #32): runs an EstellaSession for each entity with R1Link + R1Status in the R0 scene and mirrors
// the session into R1Status. Rendering the blocks is R3; this only proves connection, Welcome and chunks.
import { addPlugin, defineSystem, Mut, Query, Schedule } from 'esengine';
import type { Entity, Plugin } from 'esengine';
import { R1Link, R1Status } from '../components';
import { chunkKey } from './protocol.js';
import { EstellaSession } from './session.js';

interface Stats { welcomes: number; chunkMessages: number; nonAir: Map<string, number> }
interface Link { session: EstellaSession; stats: Stats }

// Module state outlives an App: the editor reuses its play realm for the next Play and for verify runs, so a
// session left open here would keep its R1 player id after Stop (seen in R2: a hidden realm held player 1).
const links = new Map<Entity, Link>();

function close(entity: Entity): void {
    links.get(entity)?.session.stop();
    links.delete(entity);
}

function open(url: string, player: number, name: string): Link {
    const link: Stats = { welcomes: 0, chunkMessages: 0, nonAir: new Map() };
    let state = '';
    // onMessage only runs after start(), when `session` is assigned.
    const session: EstellaSession = new EstellaSession({
        url,
        player,
        name,
        onMessage(message) {
            if (message.type === 10) {
                link.welcomes++;
                link.nonAir.clear();
                console.info(`[R2] Welcome #${link.welcomes}: player ${message.player}, lastCommandId ${message.lastCommandId}, tick ${message.tick}`);
            } else if (message.type === 11) {
                const key = chunkKey(message.position);
                const blocks = session.chunks.get(key);
                let count = 0;
                if (blocks) for (const block of blocks) if (block) count++;
                link.nonAir.set(key, count);
                if (++link.chunkMessages === 1 || link.chunkMessages % 50 === 0) {
                    console.info(`[R2] chunk ${link.chunkMessages} (${key}): ${message.compressed.length} B Brotli -> ${count} solid blocks`);
                }
            } else if (message.type === 12) {
                link.nonAir.delete(chunkKey(message.position));
            }
            if (session.state !== state) {
                state = session.state;
                console.info(`[R2] state ${state}`);
            }
        },
    });
    console.info(`[R2] connecting to ${url} as player ${player}`);
    session.start();
    return { session, stats: link };
}

export const r1LinkSystem = defineSystem(
    [Query(R1Link, Mut(R1Status))],
    (query) => {
        const seen = new Set<Entity>();
        for (const [entity, config, status] of query) {
            seen.add(entity);
            let link = links.get(entity);
            if (!config.enabled) {
                close(entity);
                status.state = 'stopped';
                continue;
            }
            link ??= open(config.url, config.player, config.name);
            links.set(entity, link);
            const { session, stats } = link;
            status.state = session.state;
            status.welcomes = stats.welcomes;
            status.player = stats.welcomes ? config.player : 0;
            status.tick = Number(session.tick);
            status.chunks = session.chunks.size;
            status.chunkMessages = stats.chunkMessages;
            let solid = 0;
            for (const count of stats.nonAir.values()) solid += count;
            status.nonAirBlocks = solid;
            status.pendingEdits = session.pendingCount;
            status.lastError = session.lastError ?? '';
        }
        // An entity that lost R1Link or was despawned (scene unloaded) no longer owns a connection.
        for (const entity of [...links.keys()]) if (!seen.has(entity)) close(entity);
    },
    { name: 'R1LinkSystem' },
);

/** Runs the link system and closes every session when its App quits (Stop, end of a verify run, page unload). */
export const r1LinkPlugin: Plugin = {
    name: 'R1Link',
    build(app) {
        app.addSystemToSchedule(Schedule.Update, r1LinkSystem);
    },
    cleanup() {
        for (const entity of [...links.keys()]) close(entity);
    },
};

addPlugin(r1LinkPlugin);

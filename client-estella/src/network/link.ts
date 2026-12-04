// R2 (issue #32): runs an EstellaSession for each entity with R1Link + R1Status in the R0 scene and mirrors
// the session into R1Status. Rendering the blocks is R3; this only proves connection, Welcome and chunks.
import { addSystemToSchedule, defineSystem, Mut, Query, Schedule } from 'esengine';
import type { Entity } from 'esengine';
import { R1Link, R1Status } from '../components';
import { chunkKey } from './protocol.js';
import { EstellaSession } from './session.js';

interface Stats { welcomes: number; chunkMessages: number; nonAir: Map<string, number> }
interface Link { session: EstellaSession; stats: Stats }

const links = new Map<Entity, Link>();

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
        for (const [entity, config, status] of query) {
            let link = links.get(entity);
            if (!config.enabled) {
                link?.session.stop();
                links.delete(entity);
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
    },
    { name: 'R1LinkSystem' },
);

addSystemToSchedule(Schedule.Update, r1LinkSystem);

// Declare your components here with defineComponent / defineTag. The editor
// imports only this module to read component schemas — keep startup code out.
// A 3D scene's own components come with the engine; this is for yours.
import { defineComponent } from 'esengine';

// R2 (issue #32): connects the R0 scene to an R1 server over WebSocket (src/network/link.ts).
// `enabled` is off (also on the R1Network entity in the R0 scene) so R0 verify runs stay offline: a socket
// that cannot connect logs browser errors, and verify fails on any logged error. For the R2 editor check,
// start tests/loopback/estella-bridge.ps1 and tick R1Link.enabled on R1Network before Play.
export const R1Link = defineComponent('R1Link', {
    enabled: false,
    url: 'ws://127.0.0.1:17778/',
    player: 1,
    name: 'Estella1',
});

// Written by the link system every frame, so the editor (inspect_entity, verify) can read the session.
export const R1Status = defineComponent('R1Status', {
    state: 'stopped',
    welcomes: 0,
    player: 0,
    tick: 0,
    chunks: 0,
    chunkMessages: 0,
    nonAirBlocks: 0,
    pendingEdits: 0,
    lastError: '',
});

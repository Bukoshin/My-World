// R0 test scene (issue #30): terrain, third-person control and collisions.
//
// Movement and camera are scene components from esengine/gameplay
// (ThirdPersonController beside the Hero's CharacterController3D, ThirdPersonCamera
// on the Camera), so this client carries no movement code of its own. Game rules,
// world state and persistence stay on the .NET server (see docs/estella/R0-REPORT.md);
// this file only makes sure the gameplay module, and with it those components, loads.
import 'esengine/gameplay';
// R2 (issue #32): optional WebSocket link to an R1 server (R1Link on the R1Network entity).
import './network/link';

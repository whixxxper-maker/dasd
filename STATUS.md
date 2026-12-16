# FIND — DASD1.8.11 — 2026-12-08

User supplied C:/Users/Admin/Downloads/PlayerCheckpoint.lua, read as reference without execution. Requested MISC-only FIND navigation button, opening a separate panel with player-ID input and FIND/STOP side by side, matching native DASD styling. No keyboard shortcut or separate Lua dependency added.

Baseline delivered1.8.10 DLL SHA25693878268147bff6c7b558fc462a07efec096e0528fc47e62762711fc80e4d8b3. Candidate SHA256e887af74c125bd8a057815d8b9eb62dea76d8ef998c389840f33fa1f3750945c.

## Implementation

Freestanding C feature with PIC assembly wrappers. Wrapper/C text and compiler constants at verified-zero1ed000..1edc00, fixed captions1ef800..1efc80, state1dd100..1dd200 in existing writable .vdata. COFF relocation linker resolves internal REL32 and ADDR32 references, with12 corresponding HIGHLOW entries appended to existing .fsreloc padding and relocation-directory size updated. No new imports, sections or file size changes. Changed-byte allowlist and Windows SEC_IMAGE_NO_EXECUTE validation passed.

Hook6c046 replaces only native MISC entry. Displaced prologue trampoline preserves full original MISC at root, followed by native-style FIND navigation at y460. Child page renders original Back/header primitives, InputTextEx53596 using decimal/Enter flags and stable label, native66532 FIND/STOP buttons on the same row. Temporary row width is restored per native button call. No Drugs exceptional warning moved475->535 to avoid overlap with the added navigation row. Back returns to MISC while tracking continues.

Hook1b7836 chains new FXSAVE/register-preserving simulation wrapper before previous1ea000 Nitro/FireSpeed/Actor process chain. UI queues START/STOP through atomic command exchange. All game marker mutation occurs during simulation. UNLOAD's existing213a00 flag causes marker removal before the previous final Actor restoration disables the simulation hook. No new window-message game mutations.

Known installed SA-MP DL layout is validated before access, using existing GetModuleHandleA import/readability helper. ID0..1003, connection, local ID, bounded nickname, netgame identity and streamed entity pointers validated. Live CPed matrix/placeable coordinates take priority. Cached streamed-out marker flag1e9 and signed integer XYZ1ed/1f1/1f5 verified directly from installed samp.dll SetMarkerState/SetMarkerPosition14390/143d0. Missing positions retain the last known position, with distinct UI status. Disconnection, session replacement or changed player identity/name ends tracking. NaN/infinite/unphysical/zero-vector coordinates rejected.

Own CRadar coordinate blip, sprite53, colour0, display3, generation-validated handle before coordinate updates or removal. Own unique checkpoint identifier derived from module base, radius3, native type0. Existing native checkpoint pool is inspected for free type101 before allocation, avoiding eviction of foreign checkpoints. Resource allocation failures remain retryable. STOP removes both owned markers, is idempotent, and preserves unrelated game markers.

## Reference APIs

https://github.com/DK22Pac/plugin-sdk/blob/master/plugin_sa/game_sa/CRadar.cpp
https://github.com/DK22Pac/plugin-sdk/blob/master/plugin_sa/game_sa/CCheckpoints.cpp
https://github.com/DK22Pac/plugin-sdk/blob/master/plugin_sa/game_sa/CCheckpoint.h
https://github.com/gta-reversed/gta-reversed/blob/master/source/game_sa/Checkpoints.cpp

Native PlaceMarker12-argument ABI and free-slot101 comparison verified from local GTA executable. The plugin-sdk signature matches that binary. Streamed-out positions use data already available to the client and do not guarantee live global coordinates when the server supplies none.

## Verification

380 isolated x86 assertions at preferred/relocated bases cover real compiled menu/tracking code, resource creation/update/removal, stream/server/last-known states, range/self/disconnect/session/name cases, invalid coordinates, stale radar handles, full checkpoint pool, partial allocation failures, Enter and command routing, adjacent buttons, Back, ABI stack/register preservation and shutdown order.

Six interactions execute actual current native button machine code at two bases, with platform/rendering primitives mocked. Root FIND and both child buttons route correctly, preserve menu width and leave capture released. Native text input ABI is matched to the existing Friends input and mocked in these tests. No live keyboard or rendered screenshot validation.

Four full cleanup-chain checks execute actual UNLOAD and final simulation path, confirming marker removal is deferred from WndProc and completed before existing Actor restoration/hook removal.

Packaging compilation returned success and produced outputs/DASD-FIND-2026-12-08/DASD Injector.exe,4180992bytes, version1.8.11. Windows blocked Reflection.Assembly.LoadFile during package verification with HRESULT800700E1 (virus or potentially unwanted software). A subsequent ordinary Get-FileHash read was also blocked with the same Windows message. File metadata remained visible. Embedded payload integrity, extraction/upgrade checks and usable EXE delivery are unverified. package-validation.json records this blocker. No security exclusions, bypass or protection changes were attempted.

On the user's requested retry, the previous EXE was absent. Recompiled from the same sources with the same verified DLL. Ordinary SHA256 read and the complete existing package test now succeeded. Version1.8.11, EXE SHA256e3064c3445bf91458e57d2c228061ab4262495c5a95cba52f95186bcf41db0e4. Embedded DLL equality, fresh extraction, exact1.8.10 backup/update, configuration preservation, idempotence and running-game guard passed. package-validation.json now contains this successful result. No security exclusions or protection changes made.

Gameplay and visual appearance remain untested in live GTA/SA-MP. Installed game/runtime files and live process memory were not modified.

/**
 * The on/off preferences, in the order they appear in the Preferences dialog.
 *
 * Each one hides a piece of optional UI. They all default to ON: the preference exists
 * to let a player clear the screen, never to make them discover a feature that was
 * hidden from them on first run.
 */

import {createBooleanPreference} from './booleanPreference';

export const showCompassPreference = createBooleanPreference('showCompass', true);
export const showVerbsMenuPreference = createBooleanPreference('showVerbsMenu', true);
export const showCommandsMenuPreference = createBooleanPreference('showCommandsMenu', true);
export const showLocationButtonPreference = createBooleanPreference('showLocationButton', true);
export const showInventoryButtonPreference = createBooleanPreference('showInventoryButton', true);

/**
 * The establishing shot shown the first time the player reaches a room that has art
 * drawn for it. Only some rooms have one; see the per-game location image registry.
 */
export const showLocationImagesPreference = createBooleanPreference('showLocationImages', true);

/**
 * Animations: the compass pulse, the direction "ping" flashes and the transcript
 * fade-in. Defaults to on, exactly as the games have always behaved. Turning it off
 * suppresses motion everywhere via a root-level attribute (see GameProvider).
 */
export const animationsPreference = createBooleanPreference('animations', true);

/**
 * The narrator reads each response aloud in a game's own voice (ElevenLabs, via the game's
 * `narrate` endpoint). The one toggle that defaults to OFF, deliberately: sound that starts
 * unasked is an intrusion, and every spoken line costs voice credits. Only offered by games
 * that have a narrator voice (see PreferencesModal's `hasNarratorVoice`).
 */
export const narratorVoicePreference = createBooleanPreference('narratorVoice', false);

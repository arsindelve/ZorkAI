/**
 * The answer to the first-run "how would you like to play?" coach mark.
 *
 * The four answers cover every combination of the two preferences it sets (narrator voice
 * and location artwork), as one big button each rather than two checkboxes and a Continue:
 * the first thing a new player meets should be a single click.
 *
 * The answer itself is stored too, so the coach mark is asked exactly once. 'dismissed' is a
 * player who closed it without answering (Escape, or a click outside): their preferences
 * stay at the defaults and they are not asked again.
 */

import {PREFERENCE_KEY_PREFIX, readStoredPreference, writeStoredPreference} from './storage';

export const MEDIA_CHOICES = ['narration', 'images', 'both', 'neither'] as const;

export type MediaChoice = (typeof MEDIA_CHOICES)[number];

export type MediaChoiceAnswer = MediaChoice | 'dismissed';

export const MEDIA_CHOICE_STORAGE_KEY = `${PREFERENCE_KEY_PREFIX}mediaChoice`;

/** The narrator voice and artwork settings each answer turns into. */
export const MEDIA_CHOICE_SETTINGS: Record<
    MediaChoice,
    {narratorVoice: boolean; showLocationImages: boolean}
> = {
    narration: {narratorVoice: true, showLocationImages: false},
    images: {narratorVoice: false, showLocationImages: true},
    both: {narratorVoice: true, showLocationImages: true},
    neither: {narratorVoice: false, showLocationImages: false},
};

function isMediaChoiceAnswer(value: string | null): value is MediaChoiceAnswer {
    return value === 'dismissed' || (MEDIA_CHOICES as readonly string[]).includes(value ?? '');
}

/** The stored answer, or undefined if the player has never been asked (or it is junk). */
export function loadMediaChoice(): MediaChoiceAnswer | undefined {
    const stored = readStoredPreference(MEDIA_CHOICE_STORAGE_KEY);
    return isMediaChoiceAnswer(stored) ? stored : undefined;
}

export function saveMediaChoice(answer: MediaChoiceAnswer): void {
    writeStoredPreference(MEDIA_CHOICE_STORAGE_KEY, answer);
}

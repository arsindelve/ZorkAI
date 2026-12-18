import {useCallback, useEffect, useRef, useState} from 'react';
import {Narrator} from './Narrator';
import type {GameResponse} from '../GameResponse';

/** The parts of a game response the narrator needs. */
export type NarratableResponse = Pick<GameResponse, 'response' | 'locationName' | 'narrationToken'>;

/** What a game client calls with each response it shows. */
export type Narrate = (
    data: NarratableResponse | undefined | null,
    options?: {opening?: boolean},
) => void;

/**
 * The narrator voice for a game client: one {@link Narrator} for the life of the page, so a new
 * response cuts off the line in progress, speaking only while `enabled` (the player's
 * narrator-voice preference).
 *
 * The returned `narrate` is what each game's response handler calls with the response exactly as
 * the server sent it (not the HTML the transcript renders). The server signed it, and it is the
 * server that decides what to speak: the response without its room-name line, or with
 * `opening: true` (a new game, a restart, or a returning player's page load) only the room the
 * player is standing in.
 *
 * While enabled, every keypress and click unlocks the narrator's audio element (a no-op once it
 * is unlocked), so Safari and iOS let the lines play when they arrive after the network round trip.
 *
 * `enabled` is read through a ref because response handlers are captured by effects and
 * mutations at render time; a captured value would keep talking after being switched off.
 * Switching it off silences the current line at once.
 */
export function useNarratorVoice(
    baseUrl: string,
    enabled: boolean,
    createNarrator: (baseUrl: string) => Pick<Narrator, 'speak' | 'stop' | 'unlock'> = (url) =>
        new Narrator(url),
): Narrate {
    const [narrator] = useState(() => createNarrator(baseUrl));
    const enabledRef = useRef(enabled);
    enabledRef.current = enabled;

    useEffect(() => {
        if (!enabled) {
            narrator.stop();
            return;
        }

        const unlock = () => narrator.unlock();
        document.addEventListener('keydown', unlock, true);
        document.addEventListener('pointerdown', unlock, true);
        return () => {
            document.removeEventListener('keydown', unlock, true);
            document.removeEventListener('pointerdown', unlock, true);
        };
    }, [enabled, narrator]);

    // Silence the voice when the game unmounts rather than letting it finish over another page.
    useEffect(() => () => narrator.stop(), [narrator]);

    return useCallback<Narrate>(
        (data, {opening = false} = {}) => {
            if (!enabledRef.current || !data) return;
            void narrator.speak({
                response: data.response,
                locationName: data.locationName,
                token: data.narrationToken,
                opening,
            });
        },
        [narrator],
    );
}

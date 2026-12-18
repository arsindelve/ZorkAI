import {useCallback, useEffect, useRef, useState} from 'react';
import {Narrator, openingDescription, withoutRoomName} from './Narrator';

/** What a game client calls with each response it shows. */
export type Narrate = (
    response: string | undefined | null,
    roomName: string | undefined | null,
    options?: {opening?: boolean},
) => void;

/**
 * The narrator voice for a game client: one {@link Narrator} for the life of the page, so a new
 * response cuts off the line in progress, speaking only while `enabled` (the player's
 * narrator-voice preference).
 *
 * The returned `narrate` is what each game's response handler calls, with the raw response (not
 * the HTML the transcript renders) and the current room:
 * - normally it speaks the response without its room-name line (see {@link withoutRoomName});
 * - with `opening: true` (a new game, a restart, or a returning player's page load) it speaks
 *   only the room the player is standing in (see {@link openingDescription}).
 *
 * `enabled` is read through a ref because response handlers are captured by effects and
 * mutations at render time; a captured value would keep talking after being switched off.
 * Switching it off silences the current line at once.
 */
export function useNarratorVoice(
    baseUrl: string,
    enabled: boolean,
    createNarrator: (baseUrl: string) => Pick<Narrator, 'speak' | 'stop'> = (url) =>
        new Narrator(url),
): Narrate {
    const [narrator] = useState(() => createNarrator(baseUrl));
    const enabledRef = useRef(enabled);
    enabledRef.current = enabled;

    useEffect(() => {
        if (!enabled) narrator.stop();
    }, [enabled, narrator]);

    // Silence the voice when the game unmounts rather than letting it finish over another page.
    useEffect(() => () => narrator.stop(), [narrator]);

    return useCallback<Narrate>(
        (response, roomName, {opening = false} = {}) => {
            if (!enabledRef.current) return;
            const raw = response ?? '';
            void narrator.speak(
                opening ? openingDescription(raw, roomName) : withoutRoomName(raw, roomName),
            );
        },
        [narrator],
    );
}

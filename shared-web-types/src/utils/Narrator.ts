/**
 * Reads game responses aloud in the narrator's voice, for the off-by-default "Narrator voice"
 * preference.
 *
 * The browser never talks to the voice provider: it posts the game's response - raw, exactly as
 * the server sent it, with the narration token that came on it - to the game's own `narrate`
 * endpoint. The server checks the token, so only text it produced can be spoken, decides which
 * part of the response to speak, and returns base64 audio (or 204 when there is nothing to say or
 * narration is unavailable, in which case the game simply stays silent).
 *
 * Only one line plays at a time. A new response, or turning the preference off, cuts off the line
 * in progress and abandons a request still in flight, so a player who types quickly never hears
 * two answers talking over each other, nor pays for lines nobody will hear.
 *
 * All lines play through one long-lived audio element. Safari (and every browser on iOS) only lets
 * an element make sound once `play()` has been called on it inside a user gesture, and our lines
 * arrive after two network round trips, long after the keypress. So the element is unlocked on the
 * player's first gesture (see {@link Narrator.unlock}) and reused for every line; a fresh element
 * per line would be blocked every time.
 */

/** The slice of HTMLAudioElement the narrator uses; a seam for tests. */
export interface NarratorAudio {
    src: string;
    play(): Promise<void>;
    pause(): void;
}

export interface NarratorDeps {
    fetch?: typeof fetch;
    createAudio?: () => NarratorAudio;
}

/** One response to speak: the fields of a GameResponse, as the server sent them. */
export interface NarrationLine {
    response: string | undefined | null;
    locationName?: string | null;
    /** The response's `narrationToken`; without one there is nothing the server will speak. */
    token?: string | null;
    /** A new game, a restart or a returning player's page load: speak only the current room. */
    opening?: boolean;
}

interface NarrationResponse {
    audio: string;
    contentType: string;
}

/** A valid WAV file with no samples: playing it inside a gesture unlocks the element, silently. */
export const SILENCE =
    'data:audio/wav;base64,UklGRiQAAABXQVZFZm10IBAAAAABAAEARKwAAIhYAQACABAAZGF0YQAAAAA=';

export class Narrator {
    private readonly fetchFn: typeof fetch;
    private readonly createAudio: () => NarratorAudio;
    private audio: NarratorAudio | undefined;
    private pending: AbortController | undefined;
    private unlocked = false;
    private speaking = false;
    // Bumped on every speak() and stop(); a reply is only played if it still matches.
    private generation = 0;

    constructor(
        private readonly baseUrl: string,
        deps: NarratorDeps = {},
    ) {
        this.fetchFn = deps.fetch ?? ((...args) => fetch(...args));
        this.createAudio = deps.createAudio ?? (() => new Audio());
    }

    /**
     * Call from inside a user gesture (a keypress or click). Plays a silent clip on the narrator's
     * one audio element so later lines, which arrive long after the gesture, are allowed to sound.
     * Does nothing once unlocked, or while a line is playing.
     */
    unlock(): void {
        if (this.unlocked || this.speaking) return;
        const audio = this.element();
        audio.src = SILENCE;
        audio.play().then(
            () => {
                this.unlocked = true;
            },
            () => {
                // Not a gesture after all, or the browser refused: try again on the next one.
            },
        );
    }

    async speak(line: NarrationLine): Promise<void> {
        this.stop();
        const generation = this.generation;

        const response = line.response ?? '';
        if (!line.token || !response.trim()) return;

        // Built before the first await: the caller may go on to rewrite its response for display.
        const body = JSON.stringify({
            response,
            locationName: line.locationName ?? null,
            token: line.token,
            opening: line.opening ?? false,
        });
        const controller = new AbortController();
        this.pending = controller;

        try {
            const reply = await this.fetchFn(`${this.baseUrl}/narrate`, {
                method: 'POST',
                headers: {'Content-Type': 'application/json', Accept: 'application/json'},
                body,
                signal: controller.signal,
            });
            if (!reply.ok || reply.status === 204) return;

            const data: NarrationResponse = await reply.json();
            if (generation !== this.generation || !data?.audio) return;

            const audio = this.element();
            audio.src = `data:${data.contentType};base64,${data.audio}`;
            this.speaking = true;
            await audio.play();
            this.unlocked = true;
        } catch {
            // A voice that fails (network, provider, an abandoned request, or the browser's autoplay
            // policy before the player has interacted with the page) must never disturb the game.
        } finally {
            if (this.pending === controller) this.pending = undefined;
        }
    }

    stop(): void {
        this.generation += 1;
        this.pending?.abort();
        this.pending = undefined;
        this.audio?.pause();
        this.speaking = false;
    }

    private element(): NarratorAudio {
        this.audio ??= this.createAudio();
        return this.audio;
    }
}

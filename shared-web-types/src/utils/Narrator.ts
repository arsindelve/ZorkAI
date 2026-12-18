/**
 * Reads game responses aloud in the narrator's voice, for the off-by-default "Narrator voice"
 * preference.
 *
 * The browser never talks to the voice provider: it posts the text to the game's own `narrate`
 * endpoint, which holds the API key and the voice, and gets back base64 audio (or 204 when there
 * is nothing to say or narration is unavailable, in which case the game simply stays silent).
 *
 * Only one line plays at a time. A new response, or turning the preference off, cuts off the line
 * in progress, and a reply that arrives after it has been superseded is dropped, so a player who
 * types quickly never hears two answers talking over each other.
 */

/** The slice of HTMLAudioElement the narrator uses; a seam for tests. */
export interface NarratorAudio {
    play(): Promise<void>;
    pause(): void;
}

export interface NarratorDeps {
    fetch?: typeof fetch;
    createAudio?: (src: string) => NarratorAudio;
}

interface NarrationResponse {
    audio: string;
    contentType: string;
}

/**
 * Game output as something worth speaking: markup stripped, entities decoded, whitespace collapsed.
 * The engine's raw responses are plain text, but this also copes with the HTML the client builds.
 */
export function narrationText(response: string | undefined | null): string {
    return (response ?? '')
        .replace(/<br\s*\/?>/gi, ' ')
        .replace(/<[^>]+>/g, ' ')
        .replace(/&nbsp;/g, ' ')
        .replace(/&gt;/g, '>')
        .replace(/&lt;/g, '<')
        .replace(/&quot;/g, '"')
        .replace(/&#39;/g, "'")
        .replace(/&amp;/g, '&')
        .replace(/\s+/g, ' ')
        .trim();
}

/**
 * The response with its room-name line removed, for speaking. The transcript shows the room name
 * as a header, but read aloud it sounds like an echo of the player's command ("go north" ...
 * "North of House"), so the voice starts with the description instead. Only a line that is
 * exactly the room name goes, matched without regard to case because the engine's location name
 * and the printed header are not always capitalised alike ("West Of House" / "West of House").
 */
export function withoutRoomName(response: string, roomName: string | undefined | null): string {
    const name = (roomName ?? '').trim();
    if (!name) return response;
    const escaped = name.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
    return response.replace(new RegExp(`^[ \\t]*${escaped}[ \\t]*\\r?$\\n?`, 'im'), '');
}

/**
 * What to speak when a game opens: a new game, a restart, or a returning player's page load.
 *
 * - A new game's response is the title block (name, trademark, release line) followed by the
 *   story's opening. The title block - always the first paragraph - and the room-name line are
 *   skipped, so Zork starts at "You are standing in an open field..." and Planetfall at its
 *   "Another routine day of drudgery..." prologue, then the first room.
 * - A returning player's response is their saved transcript, which always begins with their
 *   first command ("> ..."). Replaying it would be absurd, so only the room they are standing
 *   in is spoken.
 * - A returning player with no transcript gets a fresh "look", which begins with the room name;
 *   that is spoken like any other response, without the room name.
 */
export function openingDescription(response: string, roomName: string | undefined | null): string {
    const text = response.replace(/\r\n?/g, '\n');
    if (text.trimStart().startsWith('>')) return currentRoomDescription(text, roomName);

    const firstLine = text.trimStart().split('\n', 1)[0].trim().toLowerCase();
    const name = (roomName ?? '').trim().toLowerCase();
    if (name && firstLine === name) return withoutRoomName(text, roomName).trim();

    const paragraphs = text
        .split(/\n[ \t]*\n/)
        .map((paragraph) => paragraph.trim())
        .filter(Boolean);
    return withoutRoomName(paragraphs.slice(1).join('\n\n'), roomName).trim();
}

/**
 * The paragraph after the last line that is exactly the room name, up to the next blank line;
 * '' when there is no such line.
 */
function currentRoomDescription(text: string, roomName: string | undefined | null): string {
    const name = (roomName ?? '').trim().toLowerCase();
    if (!name) return '';
    const lines = text.split('\n');
    let start = -1;
    lines.forEach((line, index) => {
        if (line.trim().toLowerCase() === name) start = index + 1;
    });
    if (start < 0) return '';
    const paragraph: string[] = [];
    for (const line of lines.slice(start)) {
        if (!line.trim()) {
            if (paragraph.length) break;
            continue;
        }
        paragraph.push(line.trim());
    }
    return paragraph.join('\n');
}

export class Narrator {
    private readonly fetchFn: typeof fetch;
    private readonly createAudio: (src: string) => NarratorAudio;
    private current: NarratorAudio | undefined;
    // Bumped on every speak() and stop(); a reply is only played if it still matches.
    private generation = 0;

    constructor(
        private readonly baseUrl: string,
        deps: NarratorDeps = {},
    ) {
        this.fetchFn = deps.fetch ?? ((...args) => fetch(...args));
        this.createAudio = deps.createAudio ?? ((src) => new Audio(src));
    }

    async speak(response: string): Promise<void> {
        this.stop();
        const generation = this.generation;

        const text = narrationText(response);
        if (!text) return;

        try {
            const reply = await this.fetchFn(`${this.baseUrl}/narrate`, {
                method: 'POST',
                headers: {'Content-Type': 'application/json', Accept: 'application/json'},
                body: JSON.stringify({text}),
            });
            if (!reply.ok || reply.status === 204) return;

            const data: NarrationResponse = await reply.json();
            if (generation !== this.generation || !data?.audio) return;

            const audio = this.createAudio(`data:${data.contentType};base64,${data.audio}`);
            this.current = audio;
            await audio.play();
        } catch {
            // A voice that fails (network, provider, or the browser's autoplay policy before the
            // player has interacted with the page) must never disturb the game: stay silent.
        }
    }

    stop(): void {
        this.generation += 1;
        this.current?.pause();
        this.current = undefined;
    }
}

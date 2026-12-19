import {useMutation} from '@tanstack/react-query';
import {
    GameRequest,
    GameResponse,
    SessionHandler,
    Mixpanel,
    VerbsButton,
    CommandsButton,
    InventoryButton,
    LocationButton,
    DialogType,
    HintPanel,
    recentTranscript,
    HintsButton,
    isFeatureEnabled,
    transcriptFontSizePx,
    transcriptFontStack,
    transcriptLineHeight,
    formatTranscriptMarker,
    compassScale,
    useCompassFit,
    useNarratorVoice,
} from '@zork-ai/shared-types';
import config from '../config.json';
import React, {useEffect, useState} from 'react';
import {Alert, Button, CircularProgress, Snackbar} from '@mui/material';
import '@fontsource/roboto';
import Header from './components/Header.tsx';

import Server from './Server';
import {TRANSCRIPT_BASE_FONT_SIZE_PX} from './transcriptFontSize.ts';
import {ClickableText, ClickableTextHandle} from '@zork-ai/shared-types';
import {Compass, parseMoveDirection} from '@zork-ai/shared-types';

import {useGameContext} from '@zork-ai/shared-types';
import GameInput from './components/GameInput.tsx';

// --- Per-word hover highlight (CSS Custom Highlight API) ---------------------
// Lives in the client (passed to ClickableText as onMouseMove/onMouseLeave) rather
// than inside the shared ClickableText, so it loads reliably regardless of how the
// shared package resolves. Highlights only the single word under the cursor to
// signal that individual words are clickable.
const WORD_HOVER_HIGHLIGHT = 'word-hover';

const supportsHighlightApi = (): boolean =>
    typeof CSS !== 'undefined' &&
    !!CSS.highlights &&
    typeof (globalThis as {Highlight?: unknown}).Highlight !== 'undefined';

const expandToWordRange = (node: Node | null, offset: number): Range | null => {
    if (!node || node.nodeType !== Node.TEXT_NODE) return null;
    const text = node.textContent ?? '';
    if (!text) return null;
    let start = offset;
    let end = offset;
    while (start > 0 && !/\s/.test(text[start - 1])) start--;
    while (end < text.length && !/\s/.test(text[end])) end++;
    if (start === end) return null;
    const range = document.createRange();
    range.setStart(node, start);
    range.setEnd(node, end);
    return range;
};

const clearWordHighlight = (): void => {
    if (!supportsHighlightApi()) return;
    CSS.highlights.delete(WORD_HOVER_HIGHLIGHT);
};

const highlightWordAtPointer = (event: React.MouseEvent<HTMLDivElement>): void => {
    let node: Node | null = null;
    let offset = 0;
    const doc = document as Document & {
        caretPositionFromPoint?: (
            x: number,
            y: number,
        ) => {offsetNode: Node; offset: number} | null;
    };
    if (typeof doc.caretRangeFromPoint === 'function') {
        const range = doc.caretRangeFromPoint(event.clientX, event.clientY);
        if (range) {
            node = range.startContainer;
            offset = range.startOffset;
        }
    } else if (typeof doc.caretPositionFromPoint === 'function') {
        const pos = doc.caretPositionFromPoint(event.clientX, event.clientY);
        if (pos) {
            node = pos.offsetNode;
            offset = pos.offset;
        }
    }
    const wordRange = expandToWordRange(node, offset);
    const overWord = !!wordRange && wordRange.toString().trim().length > 0;

    // Pointer cursor only while hovering an actual (clickable) word, not whitespace.
    event.currentTarget.style.cursor = overWord ? 'pointer' : '';

    if (!supportsHighlightApi()) return;
    if (!overWord) {
        clearWordHighlight();
        return;
    }
    const HighlightCtor = (globalThis as {Highlight?: new (range: Range) => unknown}).Highlight!;
    // @ts-expect-error - highlights is not in older TS lib.dom typings
    CSS.highlights.set(WORD_HOVER_HIGHLIGHT, new HighlightCtor(wordRange!));
};

function Game() {
    const restoreResponse = '<Restore>';
    const saveResponse = '<Save>';
    const restartResponse = '<Restart>';

    const [playerInput, setInput] = useState<string>('');
    const [commandHistory, setCommandHistory] = useState<string[]>([]);
    const [gameText, setGameText] = useState<string[]>(['Your game is loading....']);
    const [score, setScore] = useState<string>('0');
    const [time, setTime] = useState<string>('0');
    const [inventory, setInventory] = useState<string[]>([]);
    const [inventoryActions, setInventoryActions] = useState<Record<string, string[]>>({});
    const [locationActions, setLocationActions] = useState<Record<string, string[]>>({});
    const [exits, setExits] = useState<string[]>([]);
    const [locationName, setLocationName] = useState<string>('');
    const [pingMove, setPingMove] = useState<{id: string; nonce: number}>({id: '', nonce: 0});

    const [snackBarOpen, setSnackBarOpen] = useState<boolean>(false);
    const [snackBarMessage, setSnackBarMessage] = useState<string>('');
    const [showJumpToLatest, setShowJumpToLatest] = useState<boolean>(false);
    // Hints ship dark in every environment for now. A browser can opt in for development and
    // acceptance testing with ?hints=1; isFeatureEnabled persists that override locally.
    const hintsEnabled = isFeatureEnabled('hints', config.hints_enabled === true);
    const [hintsOpen, setHintsOpen] = useState<boolean>(false);
    // The active session id, captured by gameInit. Deliberately NOT read during render:
    // SessionHandler.getSessionId() CREATES the session and reports firstTime=true only on the
    // call that created it, so a render-time reader would consume that one-shot signal before
    // gameInit runs and a brand-new player would never get the welcome dialog.
    const [activeSessionId, setActiveSessionId] = useState<string>('');
    const atBottomRef = React.useRef<boolean>(true);

    const sessionId = new SessionHandler();
    const server = new Server();

    // Counts the commands the player has typed, for the optional transcript marker.
    // A ref, not state: it is read inside the response handler, where a state value
    // captured at render time would be stale.
    const commandCount = React.useRef<number>(0);

    const gameContentElement = React.useRef<HTMLDivElement & ClickableTextHandle>(null);
    const playerInputElement = React.useRef<HTMLInputElement>(null);
    // The box the compass floats over, which is what it has to fit inside.
    const transcriptColumn = React.useRef<HTMLDivElement>(null);

    const {
        setDialogToOpen,
        restartGame,
        setRestartGame,
        saveGameRequest,
        setSaveGameRequest,
        setRestoreGameRequest,
        restoreGameRequest,
        deleteGameRequest,
        setDeleteGameRequest,
        setCopyGameTranscript,
        transcriptFontSize,
        transcriptFont,
        transcriptLineSpacing,
        transcriptMarker,
        showCompass,
        compassSize,
        showVerbsMenu,
        showCommandsMenu,
        showLocationButton,
        showInventoryButton,
        narratorVoice,
    } = useGameContext();

    const narrate = useNarratorVoice(config.base_url, narratorVoice);

    // On a short window the transcript is shorter than the compass, which would then hang
    // out of it and over the command line. This shrinks it to fit - never past the size the
    // player chose - and hides it when even the smallest size won't fit.
    const compassFit = useCompassFit(transcriptColumn, compassScale(compassSize));

    function focusOnPlayerInput() {
        if (playerInputElement.current)
            window.setTimeout(() => playerInputElement!.current!.focus(), 100);
    }

    // Save the game.
    useEffect(() => {
        if (saveGameRequest) {
            (async () => {
                saveGameRequest.sessionId = sessionId.getSessionId()[0];
                saveGameRequest.clientId = sessionId.getClientId();
                const response = await server.saveGame(saveGameRequest);
                setGameText((prevGameText) => [...prevGameText, response]);
                setSaveGameRequest(undefined);
                setSnackBarMessage('Game Saved Successfully.');
                setSnackBarOpen(true);
            })();
        }
        focusOnPlayerInput();
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [saveGameRequest]);

    // Restore a saved game
    useEffect(() => {
        if (!restoreGameRequest) return;
        setGameText([]);
        gameRestore(restoreGameRequest.id!).then((data) => {
            handleResponse(data);
            setRestoreGameRequest(undefined);
            focusOnPlayerInput();
        });
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [restoreGameRequest]);

    // Delete a saved game
    useEffect(() => {
        if (!deleteGameRequest) return;
        (async () => {
            try {
                await server.deleteSavedGame(deleteGameRequest.id!, sessionId.getClientId());
                setDeleteGameRequest(undefined);
                setSnackBarMessage('Game Deleted Successfully.');
                setSnackBarOpen(true);
                // Refresh the restore dialog to show updated list
                setDialogToOpen(DialogType.Restore);
            } catch (error) {
                console.error('Error deleting saved game:', error);
                setSnackBarMessage('Failed to delete game.');
                setSnackBarOpen(true);
            }
        })();
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [deleteGameRequest]);

    // Auto-scroll only when the player is already at the bottom; otherwise flag the
    // new content so they can jump down without losing their place in the history.
    useEffect(() => {
        if (atBottomRef.current) {
            gameContentElement.current?.scrollToBottom();
        } else {
            setShowJumpToLatest(true);
        }
    }, [gameText]);

    function handleTranscriptScroll(event: React.UIEvent<HTMLDivElement>) {
        const el = event.currentTarget;
        const atBottom = el.scrollHeight - el.scrollTop - el.clientHeight < 48;
        atBottomRef.current = atBottom;
        if (atBottom) setShowJumpToLatest(false);
    }

    function jumpToLatest() {
        gameContentElement.current?.scrollToBottom();
        atBottomRef.current = true;
        setShowJumpToLatest(false);
    }

    // Restart the game.
    useEffect(() => {
        if (!restartGame) return;
        sessionId.regenerate();
        setGameText(['']);
        gameInit().then((data) => {
            handleResponse(data, {opening: true});
            setRestartGame(false);
            setSnackBarMessage('Game Restarted Successfully.');
            setSnackBarOpen(true);
            focusOnPlayerInput();
        });
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [restartGame]);

    // Set focus to the input box on load.
    useEffect(() => {
        focusOnPlayerInput();
    }, []);

    // Load the initial text, either from the new session, or loading their old session.
    useEffect(() => {
        gameInit().then((data) => {
            handleResponse(data, {opening: true});
        });
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, []);

    function handleResponse(data: GameResponse, {opening = false}: {opening?: boolean} = {}) {
        const trimmed = (data.response ?? '').trim();
        if (trimmed === saveResponse) {
            setDialogToOpen(DialogType.Save);
            setInput('');
            return;
        }

        if (trimmed === restoreResponse) {
            setDialogToOpen(DialogType.Restore);
            setInput('');
            return;
        }

        if (trimmed === restartResponse) {
            setDialogToOpen(DialogType.Restart);
            setInput('');
            return;
        }

        // Spoken from the raw response, before it is dressed up as HTML for the transcript.
        narrate(data, {opening});

        // Style the room-name line (the line equal to the current location) as a
        // header so the transcript is scannable. Also consume any blank lines hugging
        // it so the spacing is controlled purely by the .room-header CSS margins
        // (stray <br/>s were making the gap above each header uneven).
        const roomName = (data.locationName ?? '').trim();
        if (roomName) {
            const escaped = roomName.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
            // The header is a block element, so it breaks the line on its own — no
            // <br/> needed around it. Consuming the surrounding newlines lets the CSS
            // margins fully control (and even out) the spacing.
            data.response = data.response.replace(
                new RegExp(`\\n*^[ \\t]*${escaped}[ \\t]*$\\n*`, 'm'),
                `<span class="room-header">${roomName}</span>`,
            );
        }

        // Replace newline chars with HTML line breaks and preserve leading whitespace (spaces and tabs)
        data.response = data.response
            .replace(/\t/g, '    ') // Convert tabs to 4 spaces
            .replace(/\n/g, '<br />')
            .replace(/^( +)/gm, (match) => '&nbsp;'.repeat(match.length))
            .replace(/<br \/>( +)/g, (_, spaces) => '<br />' + '&nbsp;'.repeat(spaces.length));

        // The room header is block-level, so it already breaks the line. Strip any
        // <br>/whitespace that immediately follows it — otherwise the description is
        // pushed down a full extra line, making the gap below the room name far
        // bigger than the gap above it.
        data.response = data.response.replace(
            /(<span class="room-header">[^<]*<\/span>)(?:\s|&nbsp;|<br\s*\/?>)+/i,
            '$1',
        );

        // Only render the command-echo paragraph when there's actually a command —
        // an empty <p> still carries margins and threw off the spacing above room names.
        let marker = '';
        if (playerInput) {
            commandCount.current += 1;
            const label = formatTranscriptMarker(transcriptMarker, commandCount.current);
            marker = label
                ? `<span data-testid="command-marker" class="opacity-50 font-normal mr-2">${label}</span>`
                : '';
        }
        const echo = playerInput
            ? `<p class="font-extrabold mt-3 mb-1 text-glow" style="color: var(--planetfall-primary);">${marker}> ${playerInput}</p>`
            : '';
        const textToAppend = echo + data.response;

        setGameText((prevGameText) => [...prevGameText, textToAppend]);
        setInput('');
        setLocationName(data.locationName);
        setScore(data.score.toString());
        setTime((data.time ?? 0).toString());
        setInventory(data.inventory);
        setInventoryActions(data.actionsAvailableFromInventory ?? {});
        setLocationActions(data.actionsAvailableFromLocation ?? {});
        setExits(data.exits);
    }

    // noinspection JSUnusedGlobalSymbols
    const mutation = useMutation({
        mutationFn: server.gameInput,
        onSuccess: (response) => {
            handleResponse(response);
        },
        onError: () => {
            // Error handling is done via the Alert component below
        },
    });

    function submitInput(inputValue?: string) {
        const [id] = sessionId.getSessionId();
        const valueToSubmit = (inputValue ?? playerInput).trim(); // Use parameter if provided, else fallback to state
        // Record non-empty commands for Up/Down recall, collapsing immediate repeats.
        if (valueToSubmit) {
            setCommandHistory((prev) =>
                prev[prev.length - 1] === valueToSubmit ? prev : [...prev, valueToSubmit],
            );
        }
        // Flash the compass control for the direction just moved.
        const moveDir = parseMoveDirection(valueToSubmit);
        if (moveDir) {
            setPingMove((prev) => ({id: moveDir, nonce: prev.nonce + 1}));
        }
        mutation.mutate(new GameRequest(valueToSubmit, id));
        focusOnPlayerInput();
    }

    function handleWordClicked(word: string) {
        setInput(playerInput + ' ' + word + ' ');
        focusOnPlayerInput();
        Mixpanel.track('Click on Word', {
            word: word,
        });
    }

    const handleVerbClick = (verb: string) => {
        setInput(verb + ' ');
        focusOnPlayerInput();
    };

    const handleInventoryClick = (item: string) => {
        setInput(playerInput + ' ' + item + ' ');
        focusOnPlayerInput();
    };

    const handleCommandClick = (command: string) => {
        setInput(command);
        submitInput(command);
    };

    function handleKeyDown(event: React.KeyboardEvent<HTMLInputElement>) {
        if (event.key === 'Enter') {
            Mixpanel.track('Press Enter', {});
            submitInput();
        }
    }

    async function gameInit(): Promise<GameResponse> {
        const [id, firstTime] = sessionId.getSessionId();
        if (firstTime) setDialogToOpen(DialogType.Welcome);
        setActiveSessionId(id);
        return await server.gameInit(id);
    }

    async function gameRestore(restoreGameId: string): Promise<GameResponse> {
        const [id] = sessionId.getSessionId();
        const response = server.gameRestore(restoreGameId, sessionId.getClientId(), id);
        setSnackBarMessage('Game Restored Successfully');
        setSnackBarOpen(true);
        return response;
    }

    function handleSnackbarClose() {
        setSnackBarOpen(false);
    }

    async function handleCopyToClipboard() {
        if (gameContentElement.current) {
            const success = await gameContentElement.current.copyToClipboardAsRTF();
            if (success) {
                setSnackBarMessage('Game text copied to clipboard with formatting.');
                setSnackBarOpen(true);
                Mixpanel.track('Copy to Clipboard', {});
            } else {
                setSnackBarMessage('Failed to copy text to clipboard.');
                setSnackBarOpen(true);
            }
        }
    }

    // Set the copyGameTranscript function in the context
    useEffect(() => {
        setCopyGameTranscript(() => handleCopyToClipboard);
    }, [setCopyGameTranscript]);

    return (
        <div className={'relative flex flex-col flex-1 min-h-0 mx-10 mt-20 mb-4'}>
            <div>
                <Snackbar
                    anchorOrigin={{vertical: 'top', horizontal: 'center'}}
                    onClose={handleSnackbarClose}
                    open={snackBarOpen}
                    autoHideDuration={5000}
                    message={snackBarMessage}
                />
            </div>

            <Header locationName={locationName} time={time} score={score} />

            {/* The compass floats over the transcript's top-right — the same spot the hint panel
                docks into — so hide it while hints are open and bring it back on close. That is
                on top of the user's own show/hide preference, which wins either way. */}
            {showCompass && !hintsOpen && (
                <Compass
                    ref={compassFit.compassRef}
                    onCompassClick={handleCommandClick}
                    exits={exits}
                    pingMove={pingMove}
                    data-testid="compass"
                    className="
            hidden
            md:block
            absolute
            top-24
            right-5
            z-20
            pointer-events-auto
            rounded-xl
            p-7
            "
                    style={{
                        background:
                            'linear-gradient(135deg, color-mix(in srgb, var(--planetfall-bg-medium) 14%, transparent) 0%, color-mix(in srgb, var(--planetfall-bg-dark) 14%, transparent) 100%)',
                        backdropFilter: 'blur(8px)',
                        WebkitBackdropFilter: 'blur(8px)',
                        border: '1px solid color-mix(in srgb, var(--planetfall-primary) 30%, transparent)',
                        boxShadow:
                            '0 4px 20px color-mix(in srgb, var(--planetfall-primary) 20%, transparent), 0 2px 10px rgba(0, 0, 0, 0.5)',
                        // Scale the container so rose, controls and padding move together.
                        // The scale is the player's size, shrunk if the transcript is too
                        // short for it (see compassFit above).
                        transform: `scale(${compassFit.scale})`,
                        transformOrigin: 'top right',
                        // Hidden this way, not unmounted, so it is still measured and comes
                        // back when the window grows.
                        visibility: compassFit.hidden ? 'hidden' : undefined,
                    }}
                />
            )}

            {/* flex-1/min-h-0 makes this row take every pixel between the header and the input.
                Never give it a max-h-[NNvh] cap: it stops the transcript partway down a tall
                window and strands empty space below the input (issue #614). The app root
                already locks the page to h-screen, so the input stays pinned without one. */}
            <div
                className="relative flex-1 min-h-0 flex flex-row gap-3"
                data-testid="transcript-row"
            >
                {/* Transcript column — keeps the jump pill scoped to the transcript rather
                    than spanning the hint panel too. */}
                <div ref={transcriptColumn} className="relative flex-1 min-w-0 h-full">
                    <ClickableText
                        ref={gameContentElement}
                        exits={exits}
                        onWordClick={(word) => handleWordClicked(word)}
                        onScroll={handleTranscriptScroll}
                        onMouseMove={highlightWordAtPointer}
                        onMouseLeave={clearWordHighlight}
                        className="relative flex flex-col p-6 sm:p-12 h-full overflow-auto rounded-lg border-2 shadow-lg clickable z-10"
                        style={{
                            // Set here rather than as a utility class so the whole
                            // transcript inherits one size the preference can drive.
                            fontSize: `${transcriptFontSizePx(
                                TRANSCRIPT_BASE_FONT_SIZE_PX,
                                transcriptFontSize,
                            )}px`,
                            fontFamily: transcriptFontStack(transcriptFont),
                            lineHeight: transcriptLineHeight(transcriptLineSpacing),
                            background:
                                'linear-gradient(135deg, var(--planetfall-bg-dark) 0%, #020617 100%)',
                            borderColor:
                                'color-mix(in srgb, var(--planetfall-primary) 20%, transparent)',
                            boxShadow:
                                '0 0 40px color-mix(in srgb, var(--planetfall-primary) 8%, transparent), inset 0 0 60px color-mix(in srgb, var(--planetfall-secondary) 3%, transparent)',
                            opacity: 0.8,
                        }}
                        data-testid="game-responses-container"
                    >
                        <div className="relative z-0">
                            {/* Background styling elements */}
                            <div className="absolute top-0 left-0 w-full h-full bg-[url('data:image/svg+xml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHdpZHRoPSI1IiBoZWlnaHQ9IjUiPgo8cmVjdCB3aWR0aD0iNSIgaGVpZ2h0PSI1IiBmaWxsPSIjMjEyMTIxIj48L3JlY3Q+CjxwYXRoIGQ9Ik0wIDVMNSAwWk02IDRMNCA2Wk0tMSAxTDEgLTFaIiBzdHJva2U9IiMxYTFhMWEiIHN0cm9rZS13aWR0aD0iMSI+PC9wYXRoPgo8L3N2Zz4=')] opacity-5 pointer-events-none"></div>
                            <div
                                className="absolute top-2 left-2 w-20 h-20 rounded-full blur-3xl pointer-events-none"
                                style={{
                                    background:
                                        'color-mix(in srgb, var(--planetfall-primary) 15%, transparent)',
                                }}
                            ></div>
                            <div
                                className="absolute bottom-10 right-5 w-32 h-32 rounded-full blur-3xl pointer-events-none"
                                style={{
                                    background:
                                        'color-mix(in srgb, var(--planetfall-secondary) 8%, transparent)',
                                }}
                            ></div>
                        </div>

                        {/* mt-auto pins the transcript to the bottom of the panel (terminal feel)
                        while still scrolling normally once the content overflows. */}
                        <div className="mt-auto relative z-10 w-full">
                            {gameText.map((item: string, index: number) => (
                                <p
                                    dangerouslySetInnerHTML={{__html: item}}
                                    className={`mb-4 relative z-10 ${index === gameText.length - 1 ? 'animate-fadeIn' : ''}`}
                                    key={index}
                                    data-testid="game-response"
                                ></p>
                            ))}
                        </div>
                    </ClickableText>

                    {showJumpToLatest && (
                        <button
                            type="button"
                            onClick={jumpToLatest}
                            data-testid="jump-to-latest"
                            className="absolute bottom-4 left-1/2 -translate-x-1/2 z-30 flex items-center gap-1 px-3 py-1.5 rounded-full text-xs font-mono pointer-events-auto transition-transform hover:scale-105 animate-fadeIn"
                            style={{
                                background:
                                    'color-mix(in srgb, var(--planetfall-bg-medium) 92%, transparent)',
                                border: '1px solid color-mix(in srgb, var(--planetfall-primary) 45%, transparent)',
                                color: 'var(--planetfall-primary)',
                                boxShadow: '0 4px 14px rgba(0, 0, 0, 0.5)',
                                backdropFilter: 'blur(4px)',
                            }}
                        >
                            &darr;&nbsp;New messages
                        </button>
                    )}
                </div>

                {/* Hint side panel: docked beside the transcript on desktop, full overlay of it on
                    mobile. Read-only server-side — asking costs no turn; the conversation history is
                    client-owned (persisted per session inside the shared component). */}
                {hintsEnabled && activeSessionId && (
                    <HintPanel
                        open={hintsOpen}
                        onClose={() => setHintsOpen(false)}
                        sessionId={activeSessionId}
                        ask={(question, history) =>
                            server.hint(question, history, recentTranscript(gameText))
                        }
                        className="absolute inset-0 z-30 md:relative md:inset-auto md:z-auto md:w-[340px] md:flex-none md:h-full"
                    />
                )}
            </div>

            <div
                className="flex flex-col items-stretch gap-2 px-3 sm:px-5 py-3 min-h-[90px] rounded-b-lg border-t shadow-inner"
                style={{
                    background:
                        'linear-gradient(135deg, var(--planetfall-bg-medium) 0%, var(--planetfall-bg-dark) 100%)',
                    borderColor: 'color-mix(in srgb, var(--planetfall-primary) 15%, transparent)',
                }}
            >
                {/* The command line is the primary interaction — give it its own full-width row. */}
                <GameInput
                    playerInputElement={playerInputElement}
                    isPending={mutation.isPending}
                    playerInput={playerInput}
                    setInput={setInput}
                    handleKeyDown={handleKeyDown}
                    commandHistory={commandHistory}
                />

                {mutation.isPending && (
                    <div className="p-2 flex items-center justify-center min-h-[44px]">
                        <CircularProgress
                            size={28}
                            sx={{
                                color: 'var(--planetfall-accent)',
                                boxShadow:
                                    '0 0 15px 5px color-mix(in srgb, var(--planetfall-accent) 30%, transparent)',
                                borderRadius: '50%',
                            }}
                        />
                    </div>
                )}

                {!mutation.isPending && (
                    <div
                        className="
                        flex
                        flex-row
                        justify-center
                        items-center
                        flex-wrap
                        gap-3 sm:gap-4
                        min-h-[44px]
                        "
                    >
                        {showVerbsMenu && <VerbsButton onVerbClick={handleVerbClick} />}
                        {showInventoryButton && inventory.length > 0 && (
                            <InventoryButton
                                onInventoryClick={handleInventoryClick}
                                onActionClick={handleCommandClick}
                                inventory={inventory}
                                inventoryActions={inventoryActions}
                            />
                        )}
                        {showLocationButton &&
                            Object.values(locationActions).some(
                                (actions) => actions.length > 0,
                            ) && (
                                <LocationButton
                                    onItemClick={handleInventoryClick}
                                    onActionClick={handleCommandClick}
                                    locationActions={locationActions}
                                />
                            )}
                        {showCommandsMenu && <CommandsButton onCommandClick={handleCommandClick} />}
                        {hintsEnabled && (
                            <HintsButton
                                open={hintsOpen}
                                onToggle={() => setHintsOpen((prev) => !prev)}
                            />
                        )}

                        <Button
                            variant="contained"
                            color="primary"
                            size="large"
                            onClick={() => {
                                Mixpanel.track('Click Go', {});
                                submitInput();
                            }}
                            disabled={!playerInput}
                            sx={{
                                fontWeight: 'bold',
                                minWidth: '80px',
                                padding: '4px 10px',
                                backgroundColor: 'var(--planetfall-primary)',
                                '&:hover': {
                                    backgroundColor:
                                        'color-mix(in srgb, var(--planetfall-primary) 80%, white)',
                                },
                                borderRadius: '8px',
                                transition: 'all 0.3s ease',
                            }}
                            data-testid="go-button"
                        >
                            Go
                        </Button>
                    </div>
                )}
            </div>

            {mutation.isError && (
                <Alert variant="filled" severity="error">
                    Something went wrong with your request.{' '}
                </Alert>
            )}
        </div>
    );
}

export default Game;

import React from 'react';
import {act, fireEvent, render, screen, waitFor} from '@testing-library/react';
import {DialogType, SessionHandler, useGameContext, useNarratorVoice} from '@zork-ai/shared-types';
import {useMutation} from '@tanstack/react-query';
import Game from '../Game';
import Server from '../Server';
import {preferenceDefaults} from '../__mocks__/preferenceDefaults';

jest.mock('@tanstack/react-query', () => ({useMutation: jest.fn()}));
jest.mock('@fontsource/roboto', () => ({}));
jest.mock('../Server');
jest.mock(
    '../components/GameInput',
    () =>
        (props: {
            playerInput: string;
            setInput: (value: string) => void;
            handleKeyDown: (event: React.KeyboardEvent<HTMLInputElement>) => void;
        }) => (
            <input
                data-testid="game-input"
                value={props.playerInput}
                onChange={(event) => props.setInput(event.target.value)}
                onKeyDown={props.handleKeyDown}
            />
        ),
);
jest.mock('@zork-ai/shared-types', () => {
    const actual = jest.requireActual('@zork-ai/shared-types');
    return {
        ...actual,
        useGameContext: jest.fn(),
        SessionHandler: jest.fn(),
        useNarratorVoice: jest.fn(),
        Mixpanel: {track: jest.fn()},
    };
});

describe('Game', () => {
    const mutate = jest.fn();
    // Snapshots each call: Game rewrites data.response into HTML right after narrating it, so
    // the mock's own record of the argument would show the rewritten text.
    let narrated: Array<{
        response?: string;
        locationName?: string;
        narrationToken?: string;
        opening?: boolean;
    }> = [];
    const narrate = jest.fn((data, options) => narrated.push({...data, ...options}));
    const session = {
        getSessionId: jest.fn(() => ['session-1', false]),
        getClientId: jest.fn(() => 'client-1'),
        regenerate: jest.fn(),
    };
    const server = {
        gameInit: jest.fn(),
        gameInput: jest.fn(),
        saveGame: jest.fn(),
        gameRestore: jest.fn(),
        deleteSavedGame: jest.fn(),
        hint: jest.fn(),
    };
    const context = {
        setDialogToOpen: jest.fn(),
        restartGame: false,
        setRestartGame: jest.fn(),
        saveGameRequest: undefined,
        setSaveGameRequest: jest.fn(),
        restoreGameRequest: undefined,
        setRestoreGameRequest: jest.fn(),
        deleteGameRequest: undefined,
        setDeleteGameRequest: jest.fn(),
        setCopyGameTranscript: jest.fn(),
        ...preferenceDefaults,
    };
    let mutationOptions: {onSuccess: (response: unknown) => void};

    const response = (text: string) => ({
        response: text,
        narrationToken: 'tok',
        locationName: 'Hall (North)',
        score: 7,
        moves: 3,
        inventory: ['lamp'],
        exits: ['0'],
        actionsAvailableFromInventory: {lamp: ['light lamp']},
        actionsAvailableFromLocation: {door: ['open door']},
    });

    beforeEach(() => {
        jest.clearAllMocks();
        narrated = [];
        localStorage.removeItem('ff_hints');
        Object.assign(context, {
            restartGame: false,
            saveGameRequest: undefined,
            restoreGameRequest: undefined,
            deleteGameRequest: undefined,
            narratorVoice: false,
        });
        (useNarratorVoice as jest.Mock).mockReturnValue(narrate);
        (SessionHandler as jest.Mock).mockImplementation(() => session);
        (Server as jest.MockedClass<typeof Server>).mockImplementation(
            () => server as unknown as Server,
        );
        (useGameContext as jest.Mock).mockReturnValue(context);
        (useMutation as jest.Mock).mockImplementation((options) => {
            mutationOptions = options;
            return {mutate, isPending: false, isError: false};
        });
        server.gameInit.mockResolvedValue(response('Hall (North)\n  A brass lamp is here.'));
    });

    test('loads and formats the initial game state', async () => {
        render(<Game />);

        await waitFor(() =>
            expect(screen.getByTestId('header-location')).toHaveTextContent('Hall (North)'),
        );
        const rendered = screen.getAllByTestId('game-response').at(-1)!;
        expect(rendered.innerHTML).toContain(
            '<span class="room-header">Hall (North)</span>A brass lamp is here.',
        );
        expect(screen.getByTestId('inventory-button')).toBeInTheDocument();
        expect(screen.queryByTestId('hints-button')).not.toBeInTheDocument();
    });

    test('uses the shared hint panel when the dark-launch flag is enabled', async () => {
        localStorage.setItem('ff_hints', '1');
        render(<Game />);

        const hintsButton = await screen.findByTestId('hints-button');
        fireEvent.click(hintsButton);

        expect(screen.getByTestId('hint-panel')).toBeInTheDocument();
        expect(screen.getByRole('button', {name: 'New chat'})).toBeInTheDocument();
    });

    test('submits trimmed input with the active session and records successful output', async () => {
        render(<Game />);
        await waitFor(() => expect(server.gameInit).toHaveBeenCalled());

        fireEvent.change(screen.getByTestId('game-input'), {target: {value: '  north  '}});
        fireEvent.click(screen.getByTestId('go-button'));
        expect(mutate).toHaveBeenCalledWith(
            expect.objectContaining({input: 'north', sessionId: 'session-1'}),
        );

        act(() => mutationOptions.onSuccess(response('You go north.')));
        expect(screen.getAllByTestId('game-response').at(-1)!.innerHTML).toContain(
            '&gt;   north  ',
        );
    });

    test('hands the narrator voice preference to the shared narrator', async () => {
        Object.assign(context, {narratorVoice: true});
        render(<Game />);
        await waitFor(() => expect(server.gameInit).toHaveBeenCalled());

        expect(useNarratorVoice).toHaveBeenCalledWith(expect.any(String), true);
    });

    test('narrates each response as raw text, with its room and token', async () => {
        render(<Game />);
        await waitFor(() => expect(server.gameInit).toHaveBeenCalled());

        act(() => mutationOptions.onSuccess(response('You go north.')));

        expect(narrated.at(-1)).toEqual(
            expect.objectContaining({
                response: 'You go north.',
                locationName: 'Hall (North)',
                narrationToken: 'tok',
                opening: false,
            }),
        );
    });

    test('narrates the game opening as an opening', async () => {
        server.gameInit.mockResolvedValue(
            response('ZORK AI One\n\nHall (North)\nA brass lamp is here.'),
        );
        render(<Game />);

        await waitFor(() =>
            expect(narrated).toContainEqual(
                expect.objectContaining({
                    response: 'ZORK AI One\n\nHall (North)\nA brass lamp is here.',
                    opening: true,
                }),
            ),
        );
    });

    test('does not narrate the save/restore/restart markers', async () => {
        server.gameInit.mockResolvedValue(response('<Save>'));
        render(<Game />);

        await waitFor(() => expect(context.setDialogToOpen).toHaveBeenCalledWith(DialogType.Save));
        expect(narrate).not.toHaveBeenCalled();
    });

    test.each([
        ['<Save>', DialogType.Save],
        ['<Restore>', DialogType.Restore],
        ['<Restart>', DialogType.Restart],
    ])('routes the %s response to its dialog', async (marker, dialog) => {
        server.gameInit.mockResolvedValue(response(marker));
        render(<Game />);

        await waitFor(() => expect(context.setDialogToOpen).toHaveBeenCalledWith(dialog));
    });

    test('shows request failures from the mutation', async () => {
        (useMutation as jest.Mock).mockReturnValue({mutate, isPending: false, isError: true});
        render(<Game />);

        expect(await screen.findByText(/Something went wrong/)).toBeInTheDocument();
    });
});

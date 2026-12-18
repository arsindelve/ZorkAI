import React from 'react';
import {act, fireEvent, render, screen, waitFor} from '@testing-library/react';
import {DialogType, Narrator, SessionHandler, useGameContext} from '@zork-ai/shared-types';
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
        Narrator: jest.fn(),
        Mixpanel: {track: jest.fn()},
    };
});

describe('Game', () => {
    const mutate = jest.fn();
    const narrator = {speak: jest.fn().mockResolvedValue(undefined), stop: jest.fn()};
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
        localStorage.removeItem('ff_hints');
        Object.assign(context, {
            restartGame: false,
            saveGameRequest: undefined,
            restoreGameRequest: undefined,
            deleteGameRequest: undefined,
            narratorVoice: false,
        });
        (Narrator as jest.Mock).mockImplementation(() => narrator);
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

    test('keeps quiet when the narrator voice is off', async () => {
        render(<Game />);
        await waitFor(() => expect(server.gameInit).toHaveBeenCalled());

        act(() => mutationOptions.onSuccess(response('You go north.')));

        expect(narrator.speak).not.toHaveBeenCalled();
    });

    test('speaks each response, as raw text, when the narrator voice is on', async () => {
        Object.assign(context, {narratorVoice: true});
        render(<Game />);
        await waitFor(() => expect(server.gameInit).toHaveBeenCalled());

        act(() => mutationOptions.onSuccess(response('You go north.')));

        expect(narrator.speak).toHaveBeenLastCalledWith('You go north.');
    });

    test('opens a game with only the room description, skipping the banner', async () => {
        Object.assign(context, {narratorVoice: true});
        server.gameInit.mockResolvedValue(
            response('ZORK AI One\nRevision 76\n\nHall (North)\nA brass lamp is here.\n'),
        );
        render(<Game />);

        await waitFor(() => expect(narrator.speak).toHaveBeenCalledWith('A brass lamp is here.'));
    });

    test('does not speak the room name, only what follows it', async () => {
        Object.assign(context, {narratorVoice: true});
        render(<Game />);
        await waitFor(() => expect(server.gameInit).toHaveBeenCalled());

        act(() => mutationOptions.onSuccess(response('Hall (North)\nA brass lamp is here.')));

        expect(narrator.speak).toHaveBeenLastCalledWith('A brass lamp is here.');
    });

    test('does not speak the save/restore/restart markers', async () => {
        Object.assign(context, {narratorVoice: true});
        server.gameInit.mockResolvedValue(response('<Save>'));
        render(<Game />);

        await waitFor(() => expect(context.setDialogToOpen).toHaveBeenCalledWith(DialogType.Save));
        expect(narrator.speak).not.toHaveBeenCalled();
    });

    test('turning the voice off silences it', async () => {
        Object.assign(context, {narratorVoice: true});
        const {rerender} = render(<Game />);
        await waitFor(() => expect(server.gameInit).toHaveBeenCalled());
        narrator.stop.mockClear();

        Object.assign(context, {narratorVoice: false});
        rerender(<Game />);

        expect(narrator.stop).toHaveBeenCalled();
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

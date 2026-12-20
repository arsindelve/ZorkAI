import React from 'react';
import {fireEvent, render, screen, waitFor} from '@testing-library/react';
import {
    DialogType,
    ReleaseNotesServer,
    saveMediaChoice,
    useGameContext,
} from '@zork-ai/shared-types';
import App from '../App';
import Server from '../Server';
import {preferenceDefaults} from '../__mocks__/preferenceDefaults';

jest.mock('../Game', () => () => <div data-testid="game" />);
jest.mock('../Server');
jest.mock('../menu/GameMenu', () => (props: {latestVersion: string}) => (
    <div data-testid="game-menu">{props.latestVersion}</div>
));
jest.mock(
    '../modal/WelcomeModal',
    () => (props: {open: boolean; handleClose: () => void; handleWatchVideo: () => void}) => (
        <div data-testid="welcome-modal" data-open={props.open}>
            <button onClick={props.handleClose}>close welcome</button>
            <button onClick={props.handleWatchVideo}>watch video</button>
        </div>
    ),
);
jest.mock('@zork-ai/shared-types', () => {
    const actual = jest.requireActual('@zork-ai/shared-types');
    const modal =
        (testId: string) =>
        (props: {
            open: boolean;
            games?: unknown[];
            onConfirm?: () => void;
            handleClose?: () => void;
        }) => (
            <div data-testid={testId} data-open={props.open} data-games={props.games?.length ?? 0}>
                {props.onConfirm && <button onClick={props.onConfirm}>confirm</button>}
                {props.handleClose && <button onClick={props.handleClose}>close {testId}</button>}
            </div>
        );
    return {
        ...actual,
        // useGameContext is left as the real export, which jest.config maps to the shared
        // GameContext mock. The media choice dialog renders for real inside GameAppContent
        // and reads the context through that same mock, so both see one function.
        SessionHandler: jest.fn().mockImplementation(() => ({getClientId: () => 'client-1'})),
        ReleaseNotesServer: jest.fn(),
        Mixpanel: {track: jest.fn()},
        SaveModal: modal('save-modal'),
        RestoreModal: modal('restore-modal'),
        RestartConfirmDialog: modal('restart-modal'),
        VideoDialog: modal('video-modal'),
        ReleaseNotesModal: modal('release-notes-modal'),
        PreferencesModal: modal('preferences-modal'),
    };
});

describe('App', () => {
    const server = {getSavedGames: jest.fn()};
    const context = {
        dialogToOpen: undefined as DialogType | undefined,
        setDialogToOpen: jest.fn(),
        setRestartGame: jest.fn(),
        ...preferenceDefaults,
    };

    beforeEach(() => {
        jest.clearAllMocks();
        localStorage.clear();
        context.dialogToOpen = undefined;
        (useGameContext as jest.Mock).mockReturnValue(context);
        (Server as jest.MockedClass<typeof Server>).mockImplementation(
            () => server as unknown as Server,
        );
        (ReleaseNotesServer as jest.Mock).mockResolvedValue([
            {date: '2026-07-22', name: 'v2.0', notes: 'More tests'},
        ]);
        server.getSavedGames.mockResolvedValue([{id: 'save-1'}]);
    });

    test('loads the latest release name on mount', async () => {
        render(<App />);

        expect(await screen.findByTestId('game-menu')).toHaveTextContent('v2.0');
        expect(screen.getByTestId('game')).toBeInTheDocument();
    });

    test.each([
        [DialogType.Save, 'save-modal'],
        [DialogType.Restore, 'restore-modal'],
    ])('loads saved games before opening the %s dialog', async (dialog, testId) => {
        context.dialogToOpen = dialog;
        render(<App />);

        await waitFor(() => expect(server.getSavedGames).toHaveBeenCalledWith('client-1'));
        expect(screen.getByTestId(testId)).toHaveAttribute('data-open', 'true');
        expect(screen.getByTestId(testId)).toHaveAttribute('data-games', '1');
        expect(context.setDialogToOpen).toHaveBeenCalledWith(undefined);
    });

    test.each([
        [DialogType.Video, 'video-modal'],
        [DialogType.Welcome, 'welcome-modal'],
        [DialogType.ReleaseNotes, 'release-notes-modal'],
        [DialogType.Preferences, 'preferences-modal'],
    ])('opens the %s dialog without loading saves', async (dialog, testId) => {
        context.dialogToOpen = dialog;
        render(<App />);

        await waitFor(() =>
            expect(screen.getByTestId(testId)).toHaveAttribute('data-open', 'true'),
        );
        expect(server.getSavedGames).not.toHaveBeenCalled();
    });

    test('confirms a restart through context', async () => {
        context.dialogToOpen = DialogType.Restart;
        render(<App />);

        await waitFor(() =>
            expect(screen.getByTestId('restart-modal')).toHaveAttribute('data-open', 'true'),
        );
        fireEvent.click(screen.getByText('confirm'));
        expect(context.setRestartGame).toHaveBeenCalledWith(true);
    });

    describe('first-run media choice', () => {
        const openWelcome = async () => {
            context.dialogToOpen = DialogType.Welcome;
            render(<App />);
            await waitFor(() =>
                expect(screen.getByTestId('welcome-modal')).toHaveAttribute('data-open', 'true'),
            );
        };

        test('asks how to play once the Welcome dialog is closed', async () => {
            await openWelcome();
            expect(screen.queryByTestId('media-choice-dialog')).not.toBeInTheDocument();

            fireEvent.click(screen.getByText('close welcome'));

            expect(await screen.findByTestId('media-choice-dialog')).toBeVisible();
        });

        test('asks after the intro video when the Welcome dialog led to it', async () => {
            await openWelcome();

            fireEvent.click(screen.getByText('watch video'));
            expect(screen.getByTestId('video-modal')).toHaveAttribute('data-open', 'true');
            expect(screen.queryByTestId('media-choice-dialog')).not.toBeInTheDocument();

            fireEvent.click(screen.getByText('close video-modal'));

            expect(await screen.findByTestId('media-choice-dialog')).toBeVisible();
        });

        test('the chosen answer is applied to the live preferences', async () => {
            await openWelcome();
            fireEvent.click(screen.getByText('close welcome'));

            fireEvent.click(await screen.findByTestId('media-choice-narration'));

            expect(context.setNarratorVoice).toHaveBeenCalledWith(true);
            expect(context.setShowLocationImages).toHaveBeenCalledWith(false);
            await waitFor(() =>
                expect(screen.queryByTestId('media-choice-dialog')).not.toBeInTheDocument(),
            );
        });

        test('is not asked again once answered', async () => {
            saveMediaChoice('images');
            await openWelcome();

            fireEvent.click(screen.getByText('close welcome'));

            expect(screen.queryByTestId('media-choice-dialog')).not.toBeInTheDocument();
        });

        test('closing a video opened from the menu does not ask', async () => {
            context.dialogToOpen = DialogType.Video;
            render(<App />);
            await waitFor(() =>
                expect(screen.getByTestId('video-modal')).toHaveAttribute('data-open', 'true'),
            );

            fireEvent.click(screen.getByText('close video-modal'));

            expect(screen.queryByTestId('media-choice-dialog')).not.toBeInTheDocument();
        });
    });
});

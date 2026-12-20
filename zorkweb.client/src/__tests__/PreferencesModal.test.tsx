import React from 'react';
import {render, screen, fireEvent} from '@testing-library/react';
import {PreferencesModal, useGameContext} from '@zork-ai/shared-types';

describe('PreferencesModal', () => {
    const setTranscriptFontSize = jest.fn();
    const setTranscriptFont = jest.fn();
    const setTranscriptLineSpacing = jest.fn();
    const setTranscriptMarker = jest.fn();
    const setAnimations = jest.fn();
    const setShowCompass = jest.fn();
    const setCompassSize = jest.fn();
    const setShowVerbsMenu = jest.fn();
    const setShowCommandsMenu = jest.fn();
    const setShowLocationButton = jest.fn();
    const setShowInventoryButton = jest.fn();
    const setShowLocationImages = jest.fn();
    const setNarratorVoice = jest.fn();
    const handleClose = jest.fn();

    const renderModal = (
        overrides: Record<string, unknown> = {},
        props: {hasNarratorVoice?: boolean; hasLocationImages?: boolean} = {},
    ) => {
        (useGameContext as jest.Mock).mockReturnValue({
            transcriptFontSize: 'medium',
            setTranscriptFontSize,
            transcriptFont: 'terminal',
            setTranscriptFont,
            transcriptLineSpacing: 'normal',
            setTranscriptLineSpacing,
            transcriptMarker: 'none',
            setTranscriptMarker,
            animations: true,
            setAnimations,
            showCompass: true,
            setShowCompass,
            compassSize: 'medium',
            setCompassSize,
            showVerbsMenu: true,
            setShowVerbsMenu,
            showCommandsMenu: true,
            setShowCommandsMenu,
            showLocationButton: true,
            setShowLocationButton,
            showInventoryButton: true,
            setShowInventoryButton,
            showLocationImages: true,
            setShowLocationImages,
            narratorVoice: false,
            setNarratorVoice,
            ...overrides,
        });

        return render(
            <PreferencesModal
                open={true}
                handleClose={handleClose}
                baseFontSizePx={15}
                hasNarratorVoice={props.hasNarratorVoice}
                hasLocationImages={props.hasLocationImages}
            />,
        );
    };

    const openTab = (name: string) => fireEvent.click(screen.getByRole('tab', {name}));

    beforeEach(() => {
        jest.clearAllMocks();
    });

    test('Done closes the dialog', () => {
        renderModal();

        fireEvent.click(screen.getByTestId('preferences-done'));

        expect(handleClose).toHaveBeenCalled();
    });

    describe('Tabs', () => {
        test('opens on Sound & pictures in a game with a voice and artwork', () => {
            // The first-run question tells players to come here to change their answer,
            // so it is the first thing they see.
            renderModal({}, {hasNarratorVoice: true, hasLocationImages: true});

            expect(screen.getAllByRole('tab').map((tab) => tab.textContent)).toEqual([
                'Sound & pictures',
                'Text',
                'Screen',
            ]);
            expect(screen.getByRole('tab', {selected: true})).toHaveTextContent('Sound & pictures');
        });

        test('names the tab Sound in a game with a voice but no artwork', () => {
            renderModal({}, {hasNarratorVoice: true});

            expect(screen.getByRole('tab', {selected: true})).toHaveTextContent('Sound');
            expect(screen.queryByTestId('toggle-location-images')).not.toBeInTheDocument();
        });

        test('has no such tab in a game with neither, and opens on Text', () => {
            renderModal();

            expect(screen.getAllByRole('tab')).toHaveLength(2);
            expect(screen.getByRole('tab', {selected: true})).toHaveTextContent('Text');
        });

        test('clicking a tab shows its settings and hides the rest', () => {
            renderModal({}, {hasNarratorVoice: true, hasLocationImages: true});
            expect(screen.queryByRole('switch', {name: 'Verbs'})).not.toBeInTheDocument();

            openTab('Screen');

            expect(screen.getByRole('tab', {selected: true})).toHaveTextContent('Screen');
            expect(screen.getByRole('tabpanel')).toHaveAttribute('id', 'prefs-panel-screen');
            expect(screen.getByRole('switch', {name: 'Verbs'})).toBeInTheDocument();
            expect(screen.queryByRole('switch', {name: 'Narration'})).not.toBeInTheDocument();
        });

        test('arrow keys move between tabs and wrap around', () => {
            renderModal({}, {hasNarratorVoice: true, hasLocationImages: true});
            const first = screen.getByRole('tab', {name: 'Sound & pictures'});

            fireEvent.keyDown(first, {key: 'ArrowRight'});
            expect(screen.getByRole('tab', {name: 'Text'})).toHaveAttribute(
                'aria-selected',
                'true',
            );
            expect(screen.getByRole('tab', {name: 'Text'})).toHaveFocus();

            fireEvent.keyDown(screen.getByRole('tab', {name: 'Text'}), {key: 'ArrowLeft'});
            fireEvent.keyDown(first, {key: 'ArrowLeft'});
            expect(screen.getByRole('tab', {name: 'Screen'})).toHaveAttribute(
                'aria-selected',
                'true',
            );
        });

        test('only the selected tab is in the Tab order', () => {
            renderModal({}, {hasNarratorVoice: true, hasLocationImages: true});

            expect(screen.getByRole('tab', {name: 'Sound & pictures'})).toHaveAttribute(
                'tabindex',
                '0',
            );
            expect(screen.getByRole('tab', {name: 'Text'})).toHaveAttribute('tabindex', '-1');
        });
    });

    describe('Sound & pictures', () => {
        test('the narrator is not offered by a game without a voice', () => {
            renderModal({}, {hasLocationImages: true});

            expect(screen.queryByTestId('toggle-narrator-voice')).not.toBeInTheDocument();
        });

        test('the narrator is offered, and off, when the game has a voice and it is off', () => {
            renderModal({}, {hasNarratorVoice: true});

            expect(screen.getByRole('switch', {name: 'Narration'})).not.toBeChecked();
        });

        test('the narrator switch reflects the voice being on', () => {
            renderModal({narratorVoice: true}, {hasNarratorVoice: true});

            expect(screen.getByTestId('toggle-narrator-voice')).toBeChecked();
        });

        test('turning the narrator on applies immediately', () => {
            renderModal({}, {hasNarratorVoice: true});

            fireEvent.click(screen.getByTestId('toggle-narrator-voice'));

            expect(setNarratorVoice).toHaveBeenCalledWith(true);
        });

        test('background images are not offered by a game without artwork', () => {
            renderModal({}, {hasNarratorVoice: true});

            expect(screen.queryByTestId('toggle-location-images')).not.toBeInTheDocument();
        });

        test('turning background images off applies immediately', () => {
            renderModal({}, {hasNarratorVoice: true, hasLocationImages: true});

            expect(screen.getByRole('switch', {name: 'Background images'})).toBeChecked();

            fireEvent.click(screen.getByTestId('toggle-location-images'));

            expect(setShowLocationImages).toHaveBeenCalledWith(false);
        });
    });

    describe('Text', () => {
        const renderText = (overrides: Record<string, unknown> = {}) => {
            renderModal(overrides, {hasNarratorVoice: true, hasLocationImages: true});
            openTab('Text');
        };

        test('offers all five transcript sizes, each named', () => {
            // The ladder shows a letter at each size; the name is still what a screen
            // reader announces.
            renderText();

            ['Extra Small', 'Small', 'Medium', 'Large', 'Extra Large'].forEach((name) => {
                expect(screen.getByRole('radio', {name})).toBeInTheDocument();
            });
        });

        test('preselects the current size, and names it beside the ladder', () => {
            renderText({transcriptFontSize: 'large'});

            expect(screen.getByTestId('font-size-large')).toBeChecked();
            expect(screen.getByTestId('font-size-medium')).not.toBeChecked();
            expect(document.querySelector('.prefs__value')).toHaveTextContent('Large');
        });

        test('choosing a size applies it immediately', () => {
            renderText();

            fireEvent.click(screen.getByTestId('font-size-xlarge'));

            expect(setTranscriptFontSize).toHaveBeenCalledWith('xlarge');
        });

        test('the specimen renders at the chosen size', () => {
            // One live specimen shows the real transcript, so size, font and spacing
            // are judged together.
            renderText({transcriptFontSize: 'large'});

            expect(document.querySelector('.prefs__specimen')).toHaveStyle({fontSize: '17px'});
        });

        test('the specimen renders in the chosen font and spacing', () => {
            renderText({
                transcriptFont: 'storybook',
                transcriptLineSpacing: 'roomy',
            });
            const specimen = document.querySelector('.prefs__specimen');

            expect(specimen).toHaveStyle({
                fontFamily: "Georgia, 'Iowan Old Style', 'Times New Roman', Times, serif",
            });
            expect(specimen).toHaveStyle({lineHeight: '1.8'});
        });

        test('the specimen shows the command label when one is chosen', () => {
            renderText({transcriptMarker: 'number'});

            expect(document.querySelector('.prefs__specimen-marker')).toHaveTextContent('#12');
        });

        test('the specimen shows no label when the marker is off', () => {
            renderText();

            expect(document.querySelector('.prefs__specimen-marker')).not.toBeInTheDocument();
        });

        test('offers all five typefaces, each named', () => {
            renderText();

            ['Terminal', 'Typewriter', 'Storybook', 'Modern', 'Easy to read'].forEach((name) => {
                expect(screen.getByRole('radio', {name})).toBeInTheDocument();
            });
        });

        test('preselects the current typeface', () => {
            renderText({transcriptFont: 'storybook'});

            expect(screen.getByTestId('font-storybook')).toBeChecked();
            expect(screen.getByTestId('font-terminal')).not.toBeChecked();
        });

        test('choosing a typeface applies it immediately', () => {
            renderText();

            fireEvent.click(screen.getByTestId('font-typewriter'));

            expect(setTranscriptFont).toHaveBeenCalledWith('typewriter');
        });

        test('each typeface tile shows a sample in that typeface', () => {
            renderText();

            expect(
                document.querySelector(
                    'label[for="transcript-font-typewriter"] .prefs__tile-glyph',
                ),
            ).toHaveStyle({
                fontFamily: "'Courier New', Courier, 'Nimbus Mono PS', monospace",
            });
        });

        test('line spacing defaults to Normal and is changeable', () => {
            renderText();

            expect(screen.getByTestId('line-spacing-normal')).toBeChecked();

            fireEvent.click(screen.getByTestId('line-spacing-roomy'));

            expect(setTranscriptLineSpacing).toHaveBeenCalledWith('roomy');
        });

        test('what goes before commands defaults to Nothing and is changeable', () => {
            renderText();

            expect(screen.getByRole('radio', {name: 'Nothing'})).toBeChecked();
            expect(screen.getByRole('radio', {name: 'The time'})).not.toBeChecked();

            fireEvent.click(screen.getByRole('radio', {name: 'A count'}));

            expect(setTranscriptMarker).toHaveBeenCalledWith('number');
        });
    });

    describe('Screen', () => {
        const renderScreen = (overrides: Record<string, unknown> = {}) => {
            renderModal(overrides);
            openTab('Screen');
        };

        test('animations default to on and can be turned off', () => {
            renderScreen();

            expect(screen.getByRole('switch', {name: 'Animations'})).toBeChecked();

            fireEvent.click(screen.getByTestId('toggle-animations'));

            expect(setAnimations).toHaveBeenCalledWith(false);
        });

        test('turning the compass off applies immediately', () => {
            renderScreen();

            fireEvent.click(screen.getByRole('switch', {name: 'Show the compass'}));

            expect(setShowCompass).toHaveBeenCalledWith(false);
        });

        test('compass size is selectable while the compass is on', () => {
            renderScreen();

            expect(screen.getByTestId('compass-size-large')).not.toBeDisabled();

            fireEvent.click(screen.getByTestId('compass-size-large'));

            expect(setCompassSize).toHaveBeenCalledWith('large');
        });

        test('compass size is disabled when the compass is off', () => {
            // Sizing a hidden compass does nothing, so the control must not look live.
            renderScreen({showCompass: false});

            expect(screen.getByTestId('compass-size-small')).toBeDisabled();
            expect(screen.getByTestId('compass-size-medium')).toBeDisabled();
            expect(screen.getByTestId('compass-size-large')).toBeDisabled();
        });

        test.each([
            ['Verbs', 'toggle-verbs-menu', () => setShowVerbsMenu],
            ['Commands', 'toggle-commands-menu', () => setShowCommandsMenu],
            ['Location', 'toggle-location-button', () => setShowLocationButton],
            ['Inventory', 'toggle-inventory-button', () => setShowInventoryButton],
        ])('the %s switch turns its button off', (name, testId, getSetter) => {
            renderScreen();

            expect(screen.getByRole('switch', {name})).toHaveAttribute('data-testid', testId);

            fireEvent.click(screen.getByTestId(testId));

            expect(getSetter()).toHaveBeenCalledWith(false);
        });

        test('every switch reflects its stored state', () => {
            renderScreen({
                showVerbsMenu: false,
                showCommandsMenu: false,
                showLocationButton: false,
                showInventoryButton: false,
            });

            expect(screen.getByTestId('toggle-verbs-menu')).not.toBeChecked();
            expect(screen.getByTestId('toggle-commands-menu')).not.toBeChecked();
            expect(screen.getByTestId('toggle-location-button')).not.toBeChecked();
            expect(screen.getByTestId('toggle-inventory-button')).not.toBeChecked();
        });

        test('each switch says what it is for', () => {
            renderScreen();

            expect(screen.getByRole('switch', {name: 'Verbs'})).toHaveAccessibleDescription(
                'Pick a verb to start a command.',
            );
        });
    });
});

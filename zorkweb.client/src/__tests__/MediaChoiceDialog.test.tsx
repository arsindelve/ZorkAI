import React from 'react';
import {fireEvent, render, screen} from '@testing-library/react';
import {MediaChoiceDialog, Mixpanel, loadMediaChoice, useGameContext} from '@zork-ai/shared-types';

describe('MediaChoiceDialog', () => {
    const setNarratorVoice = jest.fn();
    const setShowLocationImages = jest.fn();
    const handleClose = jest.fn();

    beforeEach(() => {
        jest.clearAllMocks();
        localStorage.clear();
        (useGameContext as jest.Mock).mockReturnValue({
            narratorVoice: false,
            setNarratorVoice,
            showLocationImages: true,
            setShowLocationImages,
        });
    });

    const renderDialog = () =>
        render(<MediaChoiceDialog open={true} handleClose={handleClose} gameName="Zork AI" />);

    test('asks one question with four big answers', () => {
        renderDialog();

        expect(screen.getByRole('dialog', {name: 'How would you like to play?'})).toBeVisible();
        expect(screen.getByRole('button', {name: /^Narration/})).toBeVisible();
        expect(screen.getByRole('button', {name: /^Background images/})).toBeVisible();
        expect(screen.getByRole('button', {name: /^Both/})).toBeVisible();
        expect(screen.getByRole('button', {name: /^Neither/})).toBeVisible();
    });

    test.each([
        ['Narration', 'narration', true, false],
        ['Background images', 'images', false, true],
        ['Both', 'both', true, true],
        ['Neither', 'neither', false, false],
    ])(
        '%s sets the narrator and artwork preferences, records the answer and closes',
        (label, answer, narratorVoice, showLocationImages) => {
            renderDialog();

            fireEvent.click(screen.getByRole('button', {name: new RegExp(`^${label}`)}));

            expect(setNarratorVoice).toHaveBeenCalledWith(narratorVoice);
            expect(setShowLocationImages).toHaveBeenCalledWith(showLocationImages);
            expect(loadMediaChoice()).toBe(answer);
            expect(Mixpanel.track).toHaveBeenCalledWith('Choose Media', {choice: answer});
            expect(handleClose).toHaveBeenCalledTimes(1);
        },
    );

    test('Escape keeps the defaults but is remembered, so it is not asked again', () => {
        renderDialog();

        fireEvent.keyDown(screen.getByRole('dialog'), {key: 'Escape'});

        expect(setNarratorVoice).not.toHaveBeenCalled();
        expect(setShowLocationImages).not.toHaveBeenCalled();
        expect(loadMediaChoice()).toBe('dismissed');
        expect(handleClose).toHaveBeenCalledTimes(1);
    });
});

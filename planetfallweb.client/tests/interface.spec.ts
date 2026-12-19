/**
 * Zork Game Interface Tests
 *
 * These tests verify the basic game interface functionality.
 *
 * NOTE: API Mocking
 * To avoid dependency on the backend API (which may not always be running),
 * these tests use Playwright's route interception to mock API responses.
 * This allows the tests to run reliably without requiring the actual backend.
 */

import {test, expect, Page} from '@playwright/test';
import {
    closeWelcomeModal,
    handlePlanetfallRoute,
    handleSaveGameRoute,
    handleRestoreGameRoute,
    handleGetSavedGamesRoute,
} from './testHelpers';

test.describe('Game Interface', () => {
    // Set up API mocking before each test
    test.beforeEach(async ({page}) => {
        // Intercept requests to the API endpoints
        await page.route('http://localhost:5000/Planetfall', handlePlanetfallRoute);

        // Explicitly intercept GET requests to /saveGame for getSavedGames
        await page.route('http://localhost:5000/Planetfall/saveGame?*', async (route) => {
            if (route.request().method() === 'GET') {
                await handleGetSavedGamesRoute(route);
            } else {
                await route.continue();
            }
        });

        // Explicitly intercept POST requests to /saveGame for saveGame
        await page.route('http://localhost:5000/Planetfall/saveGame', async (route) => {
            if (route.request().method() === 'POST') {
                await handleSaveGameRoute(route);
            } else if (route.request().method() === 'GET' && !route.request().url().includes('?')) {
                // This is a fallback for GET requests without query params
                await handleGetSavedGamesRoute(route);
            } else {
                await route.continue();
            }
        });

        await page.route('http://localhost:5000/Planetfall/restoreGame', handleRestoreGameRoute);
    });

    test('should load the game interface', async ({page}) => {
        // Close the welcome modal using the helper function
        await closeWelcomeModal(page);

        // Wait for initial game content to load
        await page.waitForSelector('[data-testid="game-responses-container"]', {state: 'visible'});

        // Check that the game container is visible
        const gameContainer = page.locator('[data-testid="game-responses-container"]');
        await expect(gameContainer).toBeVisible();

        // Check that the input field is visible
        const inputField = page.locator('[data-testid="game-input"]');
        await expect(inputField).toBeVisible();

        // Check that the initial game text is displayed
        const gameText = page.locator('[data-testid="game-response"]');
        const textContent = await gameText.first().textContent();

        // Verify that some text is displayed
        expect(textContent).toBeTruthy();
        expect(textContent?.length).toBeGreaterThan(0);
    });
});

/**
 * How far the compass runs past the bottom of the transcript it floats over, in px.
 * Zero or less means it fits. Both boxes are read in one go so a layout shift between
 * the two reads can't produce a false result; NaN (either box missing) never passes.
 */
async function compassOverhang(page: Page): Promise<number> {
    const [compass, transcript] = await Promise.all([
        page.getByTestId('compass').boundingBox(),
        page.getByTestId('game-responses-container').boundingBox(),
    ]);
    if (!compass || !transcript) return Number.NaN;
    return compass.y + compass.height - (transcript.y + transcript.height);
}

// The compass floats over the transcript's top-right corner, and its height doesn't depend
// on the window. On a short desktop window it used to run past the bottom of the transcript
// and over the command line. Real layout is the whole point here, which jsdom doesn't do.
test.describe('Compass on a short desktop window', () => {
    test.beforeEach(async ({page}) => {
        await page.route('http://localhost:5000/Planetfall', handlePlanetfallRoute);
    });

    test('shrinks the compass to stay inside the transcript at 1280x600', async ({page}) => {
        await page.setViewportSize({width: 1280, height: 600});
        await closeWelcomeModal(page);

        // Still shown - just smaller - and clear of the input bar below the transcript.
        await expect(page.getByTestId('compass')).toBeVisible();
        await expect.poll(() => compassOverhang(page)).toBeLessThanOrEqual(0);
    });

    test('hides the compass at 1280x540, where even the smallest size would not fit', async ({
        page,
    }) => {
        await page.setViewportSize({width: 1280, height: 540});
        await closeWelcomeModal(page);

        const compass = page.getByTestId('compass');
        // Attached first, so "hidden" can't pass just because the game hasn't rendered yet.
        await expect(compass).toBeAttached();
        await expect(compass).toBeHidden();
    });

    test('brings the compass back when a short window is made taller', async ({page}) => {
        await page.setViewportSize({width: 1280, height: 540});
        await closeWelcomeModal(page);
        const compass = page.getByTestId('compass');
        await expect(compass).toBeAttached();
        await expect(compass).toBeHidden();

        await page.setViewportSize({width: 1280, height: 900});

        await expect(compass).toBeVisible();
        await expect(compass).toHaveCSS('transform', 'matrix(1, 0, 0, 1, 0, 0)');
    });

    test('leaves the compass at full size on a normal window', async ({page}) => {
        await page.setViewportSize({width: 1440, height: 900});
        await closeWelcomeModal(page);

        const compass = page.getByTestId('compass');
        await expect(compass).toBeVisible();
        await expect(compass).toHaveCSS('transform', 'matrix(1, 0, 0, 1, 0, 0)');
    });
});

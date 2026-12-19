"""Real Chrome smoke test for the public playground. No external services."""
from pathlib import Path
from playwright.sync_api import sync_playwright

url = Path(__file__).resolve().parents[1].joinpath("index.html").as_uri()


def exercise(browser, width):
    page = browser.new_page(viewport={"width": width, "height": 740})
    errors = []
    page.on("pageerror", lambda error: errors.append(str(error)))
    page.goto(url)

    def check(expected):
        state = page.evaluate("""() => ({
            focus: document.activeElement.id,
            width: innerWidth, content: document.documentElement.scrollWidth,
            overflow: [...document.querySelectorAll('button,select')].some(e => {
                const rect = e.getBoundingClientRect();
                return rect.left < 0 || rect.right > innerWidth;
            })
        })""")
        assert state["focus"] == expected, (expected, state)
        assert state["width"] == width and state["content"] <= width, state
        assert not state["overflow"] and not errors, (state, errors)

    def key(name, expected):
        page.keyboard.press(name)
        check(expected)

    key("Tab", "duration")
    key("Tab", "power")
    key("Tab", "revoke")
    key("Tab", "connect")
    key("Enter", "disconnect")
    key("Space", "connect")
    key("Shift+Tab", "revoke")
    key("Enter", "reset")
    assert page.locator("#expiry").inner_text() == "Pass revoked"
    key("Enter", "reset")
    key("Shift+Tab", "end")
    key("Enter", "reset")
    assert page.locator("#expiry").inner_text() == "Pass expired"
    page.close()
    print("Keyboard and overflow passed at", width)


if __name__ == "__main__":
    with sync_playwright() as playwright:
        browser = playwright.chromium.launch(channel="chrome")
        print("Chrome", browser.version)
        for width in (320, 375, 1024):
            exercise(browser, width)
        browser.close()

# TRIFECTA — Beginner Click-by-Click Setup Guide

Welcome! You don't need any coding or GitHub experience to follow this guide.

## How Your 4 Tools Work Together (In Plain English)
- **Antigravity (me):** Designs systems, writes your C# game code, runs logic tests, and uploads updates to GitHub.
- **GitHub + GitHub Desktop:** A private cloud folder on the internet that keeps every version of your game safe and syncs files between me and your PC.
- **Unity Hub & Unity Editor:** Builds and runs your actual 3D game world, visuals, terrain, lighting, mechs, and scenes.
- **Visual Studio:** Where your code files live when you want to read, edit, or debug them alongside Unity (and where Antigravity extensions can assist you locally).

---

## Step 1: Install GitHub Desktop (Easy Visual App for GitHub)
1. Go to **https://desktop.github.com/** in your web browser.
2. Click the purple **Download for Windows** button and run the installer.
3. Open **GitHub Desktop**.
4. Click **Sign in to GitHub.com** → sign in with your `hotchinmusic-byte` account → click **Authorize desktop**.

## Step 2: Download Your `Trifecta` Repo to Your PC
1. In GitHub Desktop, click **Clone a repository from the Internet...**
2. Select **`hotchinmusic-byte/Trifecta`** from the list.
3. Under **Local path**, click **Choose...** and pick `C:\Games\Trifecta` (create a `Games` folder on your `C:` drive if you don't have one).
4. Click the blue **Clone** button.

## Step 3: Let Unity Create Your Exact Unity 6 URP Setup (One-Time Step)
Because you have the latest Unity 6 installed, we let Unity generate its own exact `Packages` and `ProjectSettings` folders once so you never get version warnings or missing shader errors:
1. Open **Unity Hub**.
2. Click the blue **New project** button (top right).
3. Select the **Universal 3D** template (NOT "3D Built-In").
4. On the right side:
   - **Project name:** `Trifecta_Temp`
   - **Location:** `C:\Games`
5. Click **Create project** and wait until the Unity Editor finishes opening.
6. Close the Unity Editor window (`X` button).
7. Open Windows File Explorer and go to **`C:\Games\Trifecta_Temp`**.
8. Select **both** the **`Packages`** folder and the **`ProjectSettings`** folder, right-click → **Copy**.
9. Go to **`C:\Games\Trifecta`**, right-click in empty space → **Paste**.
10. Go back to **`C:\Games\Trifecta_Temp\Assets`**, copy the contents (like `Scenes`, `Settings`, `InputSystem_Actions`), and paste them into **`C:\Games\Trifecta\Assets`** (keep the `_Trifecta` folder that's already there!).
11. You can now delete the `C:\Games\Trifecta_Temp` folder (it was only needed to generate those files).

## Step 4: Save Your Unity Setup Back to GitHub
1. Open **GitHub Desktop**. On the left side you'll see a list of new files (`Packages`, `ProjectSettings`, `Scenes`, etc.).
2. At the bottom-left **Summary** box, type: `Add Unity 6 URP project settings`
3. Click the blue **Commit to main** button.
4. Click the blue **Push origin** button (top bar).
   - Once pushed, I'll be able to see your exact Unity 6 packages and settings too!

## Step 5: Open `Trifecta` in Unity Hub & Hook Up Visual Studio
1. Open **Unity Hub**.
2. Click **Add** → **Add project from disk**.
3. Select **`C:\Games\Trifecta`** and click **Add Project**.
4. Click **`Trifecta`** in Unity Hub to open it.
5. In the Unity Editor top menu: click **Edit** → **Preferences...** → **External Tools**.
6. Next to **External Script Editor**, pick **Visual Studio 2022** (or your latest Visual Studio).
7. Close the Preferences window.
8. Look in the **Project** panel at the bottom of Unity: open **`Assets` → `_Trifecta` → `Core`**.
   - You'll see all your starter game code already loaded with **zero red errors** in the **Console** tab!

---

## Your Easy Daily Workflow From Now On
- **When I tell you I pushed new code:**
  1. Open **GitHub Desktop**.
  2. Click **Fetch origin** (top right) → if it turns into **Pull origin**, click it.
  3. Switch back to **Unity** — Unity automatically imports the new scripts!
- **When you make changes inside Unity (scenes, maps, placement):**
  1. Save in Unity (**File → Save**, `Ctrl + S`).
  2. Open **GitHub Desktop**.
  3. Type a short summary (e.g., `Built test canyon`), click **Commit to main**, then **Push origin**.
  4. Tell me in chat what you did and I'll build on top of your latest changes!

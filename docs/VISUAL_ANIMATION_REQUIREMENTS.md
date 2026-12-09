# DOMINO RUSH – VISUAL & ANIMATION SYSTEM REQUIREMENTS

## IMPORTANT: Extension to Existing Project

This specification extends the existing Domino Rush project.

Do NOT restart the project, rewrite existing working systems, or remove implemented functionality.

First, analyze the current project architecture and identify the changes required to support the following visual and animation requirements.

Preserve all existing gameplay rules, economy systems, PLACE/TOPPLE mechanics, rewards, Legacy systems, and backend logic.

## 1. Visual Quality Target

The final game must aim for the visual quality, polish, animation richness, and presentation standards of successful commercial mobile games such as Coin Master by Moon Active.

Use Coin Master only as a visual quality benchmark.

Do not copy its characters, artwork, UI assets, animations, or copyrighted designs.

The game must establish its own original visual identity.

### Art Direction

Use a **2.5D Stylized Cartoon** aesthetic combining:

- Fully modeled 3D domino stones.
- Colorful, magical, polished environments.
- Rounded shapes and soft edges.
- Rich, vibrant materials.
- Soft shadows and attractive lighting.
- High-quality particle effects.
- Smooth, expressive animations.
- Premium-looking 2D interface elements.
- Bright, readable icons and rewards.
- Playful animation timing and satisfying visual feedback.

The domino stones should look like real three-dimensional domino pieces, but with magical, colorful personalities.

Each stone type must have a recognizable appearance, material, color palette, symbol, and visual power.

## 2. Rendering and Game Engine

The current HTML Canvas implementation may remain as the initial prototype.

However, the architecture must support replacing the rendering layer with a professional game engine.

Preferred future engine: **Godot 4**, subject to organizational approval.

Do NOT automatically download, install, import, or depend on Godot or any other external library.

Before introducing any engine, SDK, plugin, asset, font, shader package, or dependency:

1. Verify its license and commercial usage permissions using approved local information.
2. Verify that the exact version is approved by Elbit.
3. Confirm that it is available in the approved development environment.
4. If approval cannot be established, do not use it.
5. Continue with the existing approved technologies.

The application must remain fully buildable and runnable offline.

## 3. Mandatory Architectural Separation

Separate the game into three independent layers:

### Game Logic Layer
Responsible for:
- Random stone generation.
- Sequence management.
- Combination detection.
- Reward calculation.
- Legacy effects.
- Economy and progression.
- TOPPLE outcome calculation.

### Animation Presentation Layer
Responsible for:
- Domino placement animations.
- Domino falling animations.
- Camera movements.
- Particle effects.
- Visual explosions.
- Reward animations.
- Chain reaction visualization.
- Sound and visual synchronization.

### Rendering Adapter Layer
Responsible for connecting the animation system to the currently approved rendering technology.

The game logic must never depend on the rendering engine.

Replacing the renderer must not require rewriting the game rules.

## 4. PLACE Animation

When the player presses PLACE:

1. Generate the next domino stone using the existing game logic.
2. Animate the stone entering the scene.
3. Rotate the stone slightly in three-dimensional space.
4. Place it smoothly at the end of the existing sequence.
5. Play a subtle impact animation.
6. Display a short visual effect representing its power.
7. Update the visible sequence and relevant combination indicators.

The animation should feel responsive, polished, and satisfying.

The player must be able to place stones repeatedly without waiting for unnecessarily long animations.

## 5. TOPPLE Animation

When the player presses TOPPLE:

1. Calculate and persist the complete result before beginning the animation.
2. Move the camera to reveal the domino sequence.
3. Animate the first domino falling.
4. Continue the falling sequence with convincing physical motion.
5. Trigger each stone's visual power when activated.
6. Display combination bonuses at the appropriate moments.
7. Trigger special effects for chain reactions.
8. Present a spectacular final reward sequence.
9. Display the reward summary.
10. Reset the visible sequence according to the existing gameplay rules.

The animation must follow the predetermined game outcome.

Visual physics must not independently determine rewards.

## 6. Special Domino Effects

Implement an extensible visual effects system supporting:

**Gold Stone**
- Golden particles.
- Flying coins.
- Sparkling highlights.

**Gem Stone**
- Crystal reflections.
- Colorful light bursts.
- Floating gemstones.

**Lightning Stone**
- Electric arcs.
- Blue energy flashes.
- Chain lightning effects.

**Fire Stone**
- Stylized explosions.
- Orange particles.
- Expanding shockwaves.

**Freeze Stone**
- Ice crystals.
- Blue-white particles.
- Frost effects.

**Magnet Stone**
- Magnetic energy waves.
- Attraction animations.

**Wild Stone**
- Rainbow energy.
- Magical transformation effects.

**Mystery Stone**
- Magical glow.
- Suspenseful reveal animation.
- Positive reward reveal.

IMPORTANT: Mystery Stone must always provide a beneficial outcome, as established in the gameplay specification.

**Chain Reaction Stone**
- Energy propagation.
- Multiple activation effects.
- Camera emphasis.
- Escalating visual intensity.

All effects must be configurable and reusable.

## 7. Camera System

Design a camera controller supporting:

- Smooth camera movement.
- Automatic sequence framing.
- Zoom in and out.
- Following the domino falling sequence.
- Highlighting special stones.
- Cinematic presentation of major chain reactions.
- Returning smoothly to the default gameplay view.

The camera must support increasingly long domino sequences.

## 8. Animation Speed

Support three TOPPLE presentation modes:

- NORMAL
- FAST
- SKIP

All three modes must produce exactly the same rewards and game-state changes.

Skipping an animation must never skip reward calculations or create duplicate rewards.

## 9. Performance Requirements

Target smooth performance on:

- Modern web browsers.
- Android devices.
- iOS devices.

Design for a target of 60 FPS on supported devices, with graceful degradation when necessary.

Use:

- Object pooling where appropriate.
- Efficient particle management.
- Limited simultaneous visual effects.
- Animation batching.
- Camera-based visibility optimization.
- Configurable graphics quality.

Support long domino sequences without requiring all stones to be rendered simultaneously.

## 10. Future Extensibility

The visual system must support future additions such as:

- New domino stone types.
- New magical powers.
- New environments.
- Seasonal visual themes.
- Special events.
- Branching domino paths.
- Splitter stones.
- Team events.
- Unique reward animations.

New stone types should be addable through configuration and reusable effect components wherever practical.

## 11. Development Instructions

Before modifying code:

1. Inspect the existing implementation.
2. Identify reusable components.
3. Identify architectural gaps.
4. Propose the minimum necessary changes.
5. Preserve all existing functionality.
6. Implement the rendering abstraction.
7. Implement the animation event system.
8. Improve the existing prototype using approved technologies only.
9. Add automated tests ensuring animations cannot change gameplay outcomes.
10. Document any features that require an approved 3D engine.

Do not introduce unauthorized dependencies.

Do not access the internet.

Do not assume that a free or open-source library is automatically approved for use at Elbit.

## 12. Final Objective

Build Domino Rush as a visually impressive, commercially polished, cross-platform game.

The long-term visual target is a premium 2.5D cartoon experience with beautiful 3D domino stones, cinematic chain reactions, rich particle effects, and highly polished user interactions.

The immediate objective is to establish the correct architecture and improve the existing prototype without compromising offline development or organizational compliance.

**Start by analyzing the current project and explaining which architectural changes are required. Then implement the approved changes incrementally while preserving existing functionality.**
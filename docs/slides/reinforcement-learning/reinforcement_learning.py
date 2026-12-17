# %% setup
# Run the cells in order. Change the lines marked TRY and run again.
import sys
from pathlib import Path

import matplotlib.pyplot as plt
import numpy as np
from matplotlib.patches import Rectangle

actions = ["up", "right", "down", "left"]
moves = [(-1, 0), (0, 1), (1, 0), (0, -1)]
start = 4
rock = 5
terminals = {0: 2, 6: -6, 7: 10}

gamma = 0.9
alpha = 0.5
epsilon = 0.2
max_steps = 30

# %% board
# @title Draw the greenhouse
def show_figure(fig, filename):
    if "ipykernel" in sys.modules:
        plt.show()
    else:
        folder = Path("figures")
        folder.mkdir(exist_ok=True)
        fig.savefig(folder / filename, dpi=150, bbox_inches="tight")
        print("Saved:", folder / filename)
    plt.close(fig)


def draw_board(path=None):
    labels = {0: "Berries +2", 4: "Start", 5: "Rock", 6: "Pit -6", 7: "Water +10"}
    colors = {0: "#ffeed0", 4: "#dcf5dc", 5: "#d5dbe2", 6: "#ffddd8", 7: "#d8efff"}
    fig, ax = plt.subplots(figsize=(7, 5), layout="constrained")
    ax.set(xlim=(0, 4), ylim=(3, 0))
    ax.set_aspect("equal")
    ax.axis("off")
    for tile in range(12):
        row, col = divmod(tile, 4)
        color = colors.get(tile, "#edf2f7")
        ax.add_patch(Rectangle((col, row), 1, 1, fc=color, ec="white", lw=3))
        ax.text(col + 0.1, row + 0.21, tile, color="#3b5064", size=11)
        ax.text(col + 0.5, row + 0.56, labels.get(tile, ""), ha="center",
                va="center", color="#163145", size=13, weight="bold")
    if path:
        for a, b in zip(path, path[1:]):
            if a != b:
                ax.annotate("", (b % 4 + 0.5, b // 4 + 0.5),
                            (a % 4 + 0.5, a // 4 + 0.5),
                            arrowprops=dict(arrowstyle="-|>", lw=3, color="#006851",
                                            shrinkA=20, shrinkB=20))
    ax.set_title("Greedy route" if path else "Greenhouse", loc="left", weight="bold")
    show_figure(fig, "route.png" if path else "greenhouse.png")


draw_board()

# %% step
def step(state, action):
    if state in terminals or state == rock or not 0 <= state < 12:
        raise ValueError("Start on an open tile.")
    if action not in range(4):
        raise ValueError("Choose an action from 0 to 3.")

    row, col = divmod(state, 4)
    dr, dc = moves[action]
    row, col = row + dr, col + dc
    if not (0 <= row < 3 and 0 <= col < 4):
        return state, -1, False

    next_state = row * 4 + col
    if next_state == rock:
        return state, -1, False
    if next_state in terminals:
        return next_state, terminals[next_state], True
    return next_state, -1, False

# %% blocked
my_state = None  # TRY: predict the next tile after moving right from 4.
next_state, reward, done = step(start, 1)

if my_state is None:
    print("Replace None with a tile number.")
elif my_state == next_state:
    print("Correct! The rock blocks the move. Reward:", reward, "Done:", done)
elif my_state == rock:
    print("The rock blocks the move. Where did the agent start?")
else:
    print("Look one tile to the right of Start. Can you enter it?")

# %% play
def play(route):
    state = start
    path = [state]
    rewards = []
    for action in route[:max_steps]:
        state, reward, done = step(state, action)
        path.append(state)
        rewards.append(reward)
        if done:
            break
    return path, rewards


my_route = [2, 1]  # TRY: finish the shortest route to water.
my_path, my_rewards = play(my_route)
print("Path:", my_path)
print("Rewards:", my_rewards)
if my_path[-1] == 7:
    if len(my_rewards) == 5:
        print("Correct! You reached water in five moves.")
    else:
        print("You reached water. Can you remove a detour or a blocked move?")
elif my_path[-1] == 6:
    print("You fell into the pit. Stay on the bottom row for one more move.")
elif my_path[-1] == 0:
    print("Berries end the episode. Try the other exit from Start.")
else:
    print("Keep going from tile", my_path[-1], "toward the bottom right corner.")

# %% discount
def discounted_return(rewards, gamma):
    total = 0.0
    for t, reward in enumerate(rewards):
        total += gamma ** t * reward
    return total


water_route = [2, 1, 1, 1, 0]
water_path, water_rewards = play(water_route)
berry_path, berry_rewards = play([0])

for path, rewards in [(berry_path, berry_rewards), (water_path, water_rewards)]:
    print("Path:", path)
    print("Total reward:", sum(rewards))
    print("Discounted return:", round(discounted_return(rewards, gamma), 3))

# %% patience
trial_gamma = 0.8  # TRY: compare 0.8 and 0.9.
my_goal = None  # TRY: enter the better goal tile, 0 or 7.
berries = discounted_return(berry_rewards, trial_gamma)
water = discounted_return(water_rewards, trial_gamma)
print(f"Berries: {berries:.3f}   Water: {water:.3f}")

if my_goal not in [0, 7]:
    print("Choose a goal tile. Compare the discounted returns.")
elif np.isclose(berries, water):
    print("Both routes have the same discounted return.")
elif (my_goal == 7) == (water > berries):
    print("Correct! The final +10 is multiplied by gamma four times.")
else:
    print("Compare the two numbers above. The first reward has full weight.")

# %% update
def update(Q, state, action, reward, next_state, done):
    target = reward if done else reward + gamma * Q[next_state].max()
    Q[state, action] += alpha * (target - Q[state, action])

# %% terminal
trial_Q = np.zeros((12, 4))
my_new_q = None  # TRY: predict Q[11, 0] after one move up to water.

next_state, reward, done = step(11, 0)
update(trial_Q, 11, 0, reward, next_state, done)

if my_new_q is None:
    print("Start at zero and move halfway to the target.")
elif np.isclose(my_new_q, trial_Q[11, 0]):
    print("Correct! Terminal reward:", reward, "New value:", trial_Q[11, 0])
elif my_new_q == reward:
    print("That is the target. Alpha is 0.5. How far do we move?")
else:
    print("The final move gives +10. There is no extra step cost or future value.")

# %% bootstrap
my_target = None  # TRY: predict the target for a move from 10 to 11.
next_state, reward, done = step(10, 1)
target = reward + gamma * trial_Q[next_state].max()

if my_target is None:
    print("Use the best value on tile 11 after the previous update.")
elif np.isclose(my_target, target):
    print("Correct! A time limit does not turn tile 11 into a terminal tile.")
elif my_target == reward:
    print("Tile 11 is not terminal. Include its discounted future value.")
else:
    print("Start with -1. Add 0.9 times the best current estimate on tile 11.")

# %% guided
guided_Q = np.zeros((12, 4))
trace = []
for _ in range(30):
    state = start
    for action in water_route:
        next_state, reward, done = step(state, action)
        update(guided_Q, state, action, reward, next_state, done)
        state = next_state
    trace.append([guided_Q[s, a] for s, a in zip(water_path[:-1], water_route)])

trace = np.array(trace)
print("Trips    4-down   8-right   9-right  10-right     11-up")
for trip in [1, 2, 9, 13, 30]:
    print(f"{trip:5}" + "".join(f"{value:10.3f}" for value in trace[trip - 1]))

# %% growth
# @title Plot how the estimates change on the guided route
fig, ax = plt.subplots(figsize=(8, 4.2), layout="constrained")
series = [(0, "4 down", "#006851", "-"), (2, "9 right", "#85429d", "--"),
          (4, "11 up", "#1a62a0", "-.")]
for col, label, color, line in series:
    ax.plot(range(1, 31), trace[:, col], line, color=color, lw=2.5, label=label)
ax.axhline(2, color="#9d5109", lw=1.5, ls=":", label="Berries +2")
ax.set_title("Three actions on the guided route", loc="left", weight="bold")
ax.set_xlabel("Completed trips")
ax.set_ylabel("Estimated discounted return")
ax.set_xticks([1, 5, 10, 15, 20, 25, 30])
ax.set_axisbelow(True)
ax.grid(axis="y", color="#e1e6eb")
ax.legend(loc="lower center", ncol=4, frameon=False, bbox_to_anchor=(0.5, 1.08))
show_figure(fig, "guided.png")

# %% crossing
my_trip = None  # TRY: first trip where Q[4, 2] exceeds 2.
if my_trip is None:
    print("Read the starting value in the table. Try a trip from 1 to 30.")
elif my_trip not in range(1, 31):
    print("Choose a whole number from 1 to 30.")
else:
    trip = int(my_trip)
    current = trace[trip - 1, 0]
    print(f"Trip {trip}: Q[4, 2] = {current:.4f}")
    if current <= 2:
        print("Still too low. Try a later trip.")
    elif trip > 1 and trace[trip - 2, 0] > 2:
        print("It already exceeded 2 on the previous trip. Try an earlier trip.")
    else:
        print("Correct! The estimate now beats the return from berries.")

# %% choose
def choose_action(Q, state, epsilon, rng):
    if rng.random() < epsilon:
        return int(rng.integers(4))
    row = Q[state]
    best = np.flatnonzero(row == row.max())
    return int(rng.choice(best))

# %% chance
my_percent = None  # TRY: chance of choosing the only best action, in percent.
best_percent = 100 * (1 - epsilon + epsilon / len(actions))

if my_percent is None:
    print("Count both ways to choose the best action.")
elif np.isclose(my_percent, best_percent):
    print("Correct! Random exploration can pick the best action too.")
elif np.isclose(my_percent, 100 * (1 - epsilon)):
    print("That counts exploitation. Add one quarter of the exploration chance.")
else:
    print("During exploration, all four actions have an equal chance.")

# %% train
def train(episodes, epsilon, seed):
    rng = np.random.default_rng(seed)
    Q = np.zeros((12, 4))
    history = []

    for _ in range(episodes):
        state = start
        total_reward = 0
        for _ in range(max_steps):
            action = choose_action(Q, state, epsilon, rng)
            next_state, reward, done = step(state, action)
            update(Q, state, action, reward, next_state, done)
            total_reward += reward
            state = next_state
            if done:
                break
        history.append(total_reward)
    return Q, history

# %% run
episodes = 30_000
seed = 42
Q, history = train(episodes, epsilon, seed)
print("Action order:", actions)
print("Q at Start:", Q[start].round(4))
print("First 10 totals:", history[:10])

# %% learning
# @title Compare training rewards over time
window = min(500, len(history))
weights = np.ones(window) / window
average = np.convolve(history, weights, mode="valid")
fig, ax = plt.subplots(figsize=(8, 3.8), layout="constrained")
ax.plot(range(window, len(history) + 1), average, color="#006851", lw=1.8)
ax.axhline(2, color="#9d5109", ls="--", label="One move to berries")
ax.axhline(6, color="#1a62a0", ls=":", label="Shortest route to water")
ax.set_title(f"Training reward over the last {window} episodes", loc="left",
             weight="bold")
ax.set_xlabel("Episode")
ax.set_ylabel("Mean total reward")
ax.legend(frameon=False, ncol=2, loc="lower center", bbox_to_anchor=(0.5, 1.08))
ax.set_axisbelow(True)
ax.grid(axis="y", color="#e1e6eb")
show_figure(fig, "training.png")

count = min(1000, len(history))
print(f"Mean of first {count:,} totals: {np.mean(history[:count]):.3f}")
print(f"Mean of last {count:,} totals:  {np.mean(history[-count:]):.3f}")

# %% evaluate
def evaluate(Q):
    state = start
    path = [state]
    rewards = []
    for _ in range(max_steps):
        action = int(np.argmax(Q[state]))
        state, reward, done = step(state, action)
        path.append(state)
        rewards.append(reward)
        if done:
            break
    return path, rewards

# %% policy
path, rewards = evaluate(Q)
print("Greedy path:", path)
print("Rewards:", rewards)
print("Total reward:", sum(rewards))
print("Discounted return:", round(discounted_return(rewards, gamma), 3))
draw_board(path)

# %% compare
trial_epsilon = 0.0  # TRY: compare 0.0 and 0.2 with the same seed.
my_end = None  # TRY: predict the final tile in a greedy evaluation.
other_Q, other_history = train(episodes, trial_epsilon, seed)
other_path, other_rewards = evaluate(other_Q)

if my_end is None:
    print("Guess the last tile. Replace None with its number and run again.")
elif my_end == other_path[-1]:
    print("Correct! Greedy path:", other_path, "Total reward:", sum(other_rewards))
elif other_path[-1] == 0:
    print("The agent picked the nearby reward. Which tile is directly above Start?")
else:
    print("Check the path again:", other_path)

# %% hide
my_rule = None  # TRY: choose 1, 2 or 3 for the hiders' goal.

if my_rule == 2:
    print("Correct! Blocking a line of sight can make a box useful.")
elif my_rule == 1:
    print("Moving a box is a possible strategy. What is the team trying to achieve?")
elif my_rule == 3:
    print("The greenhouse had a water goal. What matters in hide-and-seek?")
else:
    print("Choose 1, 2 or 3 after watching the clip.")

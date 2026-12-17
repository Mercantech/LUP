# %% setup
# Run in order. Change the values marked TRY and run again.
import sys
from pathlib import Path

import matplotlib.pyplot as plt
import numpy as np
from sklearn.metrics import accuracy_score, confusion_matrix, f1_score
from sklearn.metrics import precision_score, recall_score
from sklearn.neighbors import KNeighborsClassifier

names = ["Daisy", "Tulip"]

# %% training
# Each row contains petal length (mm), width (mm) and a label.
train = np.array([
    [14,  4, 0], [16,  9, 0], [19,  5, 0], [20, 12, 0],
    [23,  7, 0], [26, 11, 0], [23, 14, 1], [27,  6, 1],
    [29, 12, 1], [31, 16, 1], [34,  9, 1], [37, 14, 1],
])

X_train = train[:, :2]
y_train = train[:, 2]

print("Measurements:", X_train[0])
print("Label:", y_train[0], names[y_train[0]])
print("Rows and features:", X_train.shape)

# %% model
model = KNeighborsClassifier(n_neighbors=5)
model.fit(X_train, y_train)
sample = [[25, 9]]
print("Class order:", model.classes_)

# %% neighbors
distances, indices = model.kneighbors(sample)
votes = y_train[indices[0]]
for rank, index in enumerate(indices[0], start=1):
    length, width = X_train[index]
    print(f"{rank}. {length} x {width} mm   {distances[0, rank-1]:.2f} mm away"
          f"   {names[y_train[index]]}")

# %% map
# @title Plot the five nearest neighbors
def show_figure(fig, filename):
    if "ipykernel" in sys.modules:
        plt.show()
    else:
        folder = Path("figures")
        folder.mkdir(exist_ok=True)
        fig.savefig(folder / filename, dpi=150, bbox_inches="tight")
        print("Saved:", folder / filename)
    plt.close(fig)


def plot_neighbors(point):
    _, neighbors = model.kneighbors(point)
    x, y = point[0]
    fig, ax = plt.subplots(figsize=(8, 5.3), layout="constrained")
    for a, b in X_train[neighbors[0]]:
        ax.plot([x, a], [y, b], color="#64748b", linestyle="--", zorder=1)
    for label, marker, color in [(0, "o", "#047464"), (1, "^", "#8c3c91")]:
        rows = X_train[y_train == label]
        ax.scatter(rows[:, 0], rows[:, 1], marker=marker, s=130, color=color,
                   label=names[label], zorder=2)
    ax.scatter(x, y, marker="*", s=340, color="#ffbf35", edgecolor="#523200",
               label="Sample", zorder=3)
    ax.set_aspect("equal")
    ax.set_xlabel("Petal length (mm)")
    ax.set_ylabel("Petal width (mm)")
    ax.set_title(f"Five nearest neighbors of ({x}, {y})", loc="left", weight="bold")
    ax.set_axisbelow(True)
    ax.grid(color="#e1e6eb")
    ax.margins(0.10)
    ax.legend(loc="lower right", frameon=False, ncol=3, bbox_to_anchor=(1, 1.08))
    show_figure(fig, "neighbors.png")


plot_neighbors(sample)

# %% count
my_votes = None  # TRY: enter the number of Tulip votes.

if my_votes is None:
    print("Replace None with a number from 0 to 5.")
elif my_votes == sum(votes):
    print("Correct! Divide by five to get the Tulip score.")
elif my_votes == 5 - sum(votes):
    print("Those are the Daisy votes. Count the triangles.")
else:
    print("Count only the Tulip points connected to the star.")

# %% predict
label = model.predict(sample)[0]
probabilities = model.predict_proba(sample)[0]
print("Prediction:", label, names[label])
print("Daisy and Tulip scores:", probabilities)

# %% k
for k in [1, 3, 5]:
    candidate = KNeighborsClassifier(n_neighbors=k)
    candidate.fit(X_train, y_train)
    score = candidate.predict_proba(sample)[0, 1]
    result = candidate.predict(sample)[0]
    print(f"k = {k}   Tulip score = {score:.2f}   Prediction = {names[result]}")

# %% explore
new_sample = [[24, 9]]  # TRY: change only the length to 25 and run again.
print("Measurements:", new_sample[0])
print("Tulip score:", model.predict_proba(new_sample)[0, 1])
print("Prediction:", names[model.predict(new_sample)[0]])

# %% validation
validation = np.array([
    [25,  9, 1], [35,  9, 1], [18,  6, 0], [24,  9, 1], [29, 14, 1],
    [26, 10, 0], [21, 12, 0], [28,  7, 1], [25,  6, 0], [27, 14, 0],
])
ids = "ABCDEFGHIJ"
X_val = validation[:, :2]
y_val = validation[:, 2]
scores = model.predict_proba(X_val)[:, 1]

# %% threshold
threshold = 0.5  # TRY: compare 0.4 and 0.8, then return to 0.5.
predictions = (scores >= threshold).astype(int)

print("ID  Score  Actual  Predicted")
for key, score, actual, predicted in zip(ids, scores, y_val, predictions):
    flag = "  *" if actual != predicted else ""
    print(f"{key}    {score:.1f}   {names[actual]}   {names[predicted]}{flag}")

# %% errors
my_fp = None  # TRY: count Daisy rows predicted as Tulip.
my_fn = None  # TRY: count Tulip rows predicted as Daisy.

fp_ids = [i for i, y, p in zip(ids, y_val, predictions) if y == 0 and p == 1]
fn_ids = [i for i, y, p in zip(ids, y_val, predictions) if y == 1 and p == 0]
if my_fp is None or my_fn is None:
    print("Replace both None values with your counts.")
elif (my_fp, my_fn) == (len(fp_ids), len(fn_ids)):
    print("Correct! FP:", fp_ids, "FN:", fn_ids)
elif (my_fn, my_fp) == (len(fp_ids), len(fn_ids)):
    print("Check the direction. An FP is a Daisy predicted as a Tulip.")
elif my_fp != len(fp_ids):
    print("Check the starred rows that say Daisy under Actual.")
else:
    print("Your FP count is right. Which Tulips did the model miss?")

# %% matrix
cm = confusion_matrix(y_val, predictions, labels=[0, 1])
tn, fp, fn, tp = cm.ravel()
print("Rows: actual. Columns: predicted. Order: Daisy, Tulip.")
print(cm)
print(f"TN = {tn}   FP = {fp}   FN = {fn}   TP = {tp}")

# %% metrics
def report(actual, predicted):
    print(f"Accuracy:  {accuracy_score(actual, predicted):.1%}")
    print(f"Precision: {precision_score(actual, predicted, zero_division=0):.1%}")
    print(f"Recall:    {recall_score(actual, predicted, zero_division=0):.1%}")
    print(f"F1:        {f1_score(actual, predicted, zero_division=0):.1%}")


report(y_val, predictions)

# %% prices
costs = {}
print("Threshold   FP   FN   Accuracy   Cost")
for cutoff in [0.4, 0.5, 0.8]:
    choices = (scores >= cutoff).astype(int)
    counts = confusion_matrix(y_val, choices, labels=[0, 1])
    _, false_positives, false_negatives, _ = counts.ravel()
    cost = false_positives + 4 * false_negatives
    costs[cutoff] = int(cost)
    accuracy = accuracy_score(y_val, choices)
    print(f"{cutoff:9.1f}   {false_positives:2}   {false_negatives:2}"
          f"   {accuracy:8.0%}   {cost:4}")

# %% chart
# @title Compare validation costs
fig, ax = plt.subplots(figsize=(7, 3), layout="constrained")
bars = ax.barh([str(t) for t in costs], list(costs.values()), color="#047464")
ax.bar_label(bars, padding=5, fontsize=11, weight="bold")
ax.invert_yaxis()
ax.set_xlim(0, max(costs.values()) * 1.15)
ax.set_xlabel("Penalty points (1 per FP, 4 per FN)")
ax.set_ylabel("Threshold")
ax.set_title("Cost on 10 validation flowers", loc="left", weight="bold")
ax.spines[["top", "right"]].set_visible(False)
show_figure(fig, "costs.png")

# %% choice
my_threshold = None  # TRY: choose 0.4, 0.5 or 0.8 using validation cost.
frozen_threshold = None

if my_threshold not in costs:
    print("Choose one of the three thresholds in the table.")
elif costs[my_threshold] > min(costs.values()):
    print(f"Cost: {costs[my_threshold]}. Which row costs less? Count each FN four times.")
else:
    frozen_threshold = my_threshold
    print("Locked threshold:", frozen_threshold)

# %% test
# @title Run the final test with the locked threshold
# Run only after choosing the threshold. Do not tune on test results.
if frozen_threshold is None:
    print("Test paused. Choose the lowest validation cost first.")
else:
    test = np.array([
        [16, 4, 0], [23, 12, 0], [27, 10, 1],
        [31, 15, 1], [20, 10, 0], [26,  6, 1],
    ])
    X_test = test[:, :2]
    y_test = test[:, 2]
    test_scores = model.predict_proba(X_test)[:, 1]
    test_pred = (test_scores >= frozen_threshold).astype(int)
    test_matrix = confusion_matrix(y_test, test_pred, labels=[0, 1])
    print("Scores:", test_scores)
    print("Predictions:", test_pred)
    print("Correct labels:", y_test)
    print("Test matrix:")
    print(test_matrix)
    report(y_test, test_pred)
    print("Test cost:", test_matrix[0, 1] + 4 * test_matrix[1, 0])

# %% pair
pair_k = 3  # TRY: compare 1, 3 and 5 neighbors on validation only.
candidate = KNeighborsClassifier(n_neighbors=pair_k)
candidate.fit(X_train, y_train)
pair_scores = candidate.predict_proba(X_val)[:, 1]
pair_predictions = (pair_scores >= 0.5).astype(int)
pair_cm = confusion_matrix(y_val, pair_predictions, labels=[0, 1])
pair_fp = pair_cm[0, 1]
pair_fn = pair_cm[1, 0]
print("Neighbors:", pair_k, "Prediction for A:", names[pair_predictions[0]])
print("FP:", pair_fp, "FN:", pair_fn, "Cost:", pair_fp + 4 * pair_fn)

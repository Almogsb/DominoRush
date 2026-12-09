// Displayed wallet during a TOPPLE presentation. The authoritative wallet always comes from the
// server; this model only interpolates between the wallet shown before the run and the committed
// wallet after it, in proportion to the rewards presented so far. It can therefore never show more
// than was committed, never count a reward twice, and always ends exactly on the committed values,
// whether the presentation plays to the end, runs Fast or is skipped.

function toMap(wallet) {
  const map = new Map();
  for (const balance of wallet || []) {
    map.set(balance.rewardType, balance.amount);
  }
  return map;
}

export class WalletDisplay {
  constructor() {
    this.values = new Map();
    this.reveal = null;
  }

  /** Authoritative snapshot (bootstrap or PLACE); cancels any running reveal. */
  set(wallet) {
    this.values = toMap(wallet);
    this.reveal = null;
  }

  /**
   * @param start wallet displayed before the run
   * @param end committed wallet after the run (ToppleResponse.wallet)
   * @param totals presented reward totals per type (the cue script totals)
   */
  beginReveal(start, end, totals) {
    const startMap = toMap(start);
    const endMap = toMap(end);
    const types = new Set([...startMap.keys(), ...endMap.keys()]);
    const plan = new Map();
    for (const type of types) {
      const total = (totals || []).filter((t) => t.rewardType === type).reduce((sum, t) => sum + t.amount, 0);
      plan.set(type, { from: startMap.get(type) || 0, to: endMap.get(type) || 0, total, presented: 0 });
    }
    this.reveal = plan;
  }

  /** A presented share of a reward reached the HUD. Over-delivery is clamped by construction. */
  credit(rewardType, amount) {
    const entry = this.reveal && this.reveal.get(rewardType);
    if (entry && amount > 0) {
      entry.presented = Math.min(entry.total, entry.presented + amount);
    }
  }

  finish() {
    if (!this.reveal) {
      return;
    }
    const values = new Map();
    for (const [type, entry] of this.reveal) {
      values.set(type, entry.to);
    }
    this.values = values;
    this.reveal = null;
  }

  get revealing() {
    return this.reveal !== null;
  }

  value(rewardType) {
    if (this.reveal) {
      const entry = this.reveal.get(rewardType);
      if (!entry) {
        return this.values.get(rewardType) || 0;
      }
      if (entry.total <= 0) {
        return entry.from;
      }
      const fraction = Math.min(1, entry.presented / entry.total);
      return entry.from + Math.floor((entry.to - entry.from) * fraction);
    }
    return this.values.get(rewardType) || 0;
  }
}

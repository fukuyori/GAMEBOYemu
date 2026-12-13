"""The APU of gb_model.py, one T-state at a time, written apart from emu/gb/apu.fs from what its header and
docs/emu/gb say (Pan Docs, the gbdev wiki, and the choices made from Blargg's and gambatte's tests):
- T-state x (from power on) belongs to sample x * 48000 // 4194304. Its level is the state after the events and
  the writes at its start. A sample is (the sum over its T-states of the channels sent left (right) times NR50's
  volume + 1) * 64 // its T-states. A DAC gives 15 - 2d for digital d, 0 when off; a stopped channel gives d = 0.
- At T-state d: first the channels' steps due at d, then the frame sequencer's tick when SYS bit 12 falls at d.
- Pulse: a step every (2048 - f) * 4; the position goes on and its duty bit (gbdev's table, leftmost first) is kept
  as the output bit (0 after power on). Wave: every (2048 - f) * 2 the next nibble is read. Noise: every
  divisor (8, 16, 32 ... 112) << shift an LFSR step (none for shifts 14 and 15): XNOR of bits 0 and 1 into bit 15
  (and 7), shift right; the output is bit 0.
- A trigger: the first step after period + 8 (pulse), + 6 (wave), + period (noise); a tick of the frame sequencer
  in the next 4 T-states is done first. The envelope gets 1 more when the next tick is step 7; length rules of
  Pan Docs; the DMG's wave RAM corruption when the wave channel reads 2 T-states after the trigger.
- Wave RAM while the wave channel runs: only at the T-state it read, and then its byte.
- Power on: the next step is 0; if DIV bit 4 is 1 four T-states after the write, the first tick does nothing (it
  counts as a tick without length clocking and not step 7).
"""

GB = 4194304
RATE = 48000
MASK = bytes((0x80, 0x3F, 0x00, 0xFF, 0xBF, 0xFF, 0x3F, 0x00, 0xFF, 0xBF, 0x7F, 0xFF, 0x9F, 0xFF, 0xBF, 0xFF,
              0xFF, 0x00, 0x00, 0xBF, 0x00, 0x00, 0x70, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF)) + bytes(16)
BOOT = bytes((0x80, 0xBF, 0xF3, 0xFF, 0xBF, 0x00, 0x3F, 0x00, 0xFF, 0xBF, 0x7F, 0xFF, 0x9F, 0xFF, 0xBF, 0x00,
              0xFF, 0x00, 0x00, 0xBF, 0x77, 0xF3, 0xF1))
WAVE_BOOT = bytes((0x84, 0x40, 0x43, 0xAA, 0x2D, 0x78, 0x92, 0x3C, 0x60, 0x59, 0x59, 0xB0, 0x34, 0xB8, 0x2E, 0xDA))
DUTY = ('00000001', '10000001', '10000111', '01111110')
NEVER = 1 << 62


class Apu:
    def __init__(self, machine):
        self.m = machine
        self.r = bytearray(48); self.r[:23] = BOOT; self.r[32:] = WAVE_BOOT
        self.on = [True, False, False, False]
        self.length = [0] * 4; self.len_en = [False] * 4; self.freq = [0x7C1, 0, 0]
        self.next = [24, NEVER, NEVER, NEVER]; self.pos = [2, 0, 0]; self.bit = [0, 0]
        self.vol = [0] * 4; self.env_timer = [8, 0, 0, 0]; self.env_per = [3, 0, 0, 0]; self.env_up = [False] * 4
        self.buf = 0; self.last_read = None; self.lfsr = 0
        self.shadow = 0; self.sweep_timer = 0; self.sweep_en = False; self.neg_used = False; self.sweep_off = None
        self.power = True; self.step = 1; self.skip = False; self.pulled = None
        self.sum_l = self.sum_r = self.count = 0
        self.samples = []

    def reg(self, a): return self.r[a - 0xFF10]

    def dac(self, n):
        return bool(self.reg(0xFF1A) & 128) if n == 2 else bool(self.reg(0xFF12 + 5 * n) & 0xF8)

    def period(self, n):
        if n < 2: return (2048 - self.freq[n]) * 4
        if n == 2: return (2048 - self.freq[2]) * 2
        p = self.reg(0xFF22); return (16 * (p & 7) if p & 7 else 8) << (p >> 4)

    def digital(self, n):
        if not self.on[n]: return 0
        if n < 2: return self.vol[n] if self.bit[n] else 0
        if n == 2:
            code = self.reg(0xFF1C) >> 5 & 3
            return self.buf >> (code - 1) if code else 0
        return self.vol[3] if self.lfsr & 1 else 0

    # ------------------------------------------------------------ each T-state
    def dot(self, d):
        """The T-state d - 1 is counted; then the events at d."""
        left = right = 0
        for n in range(4):
            level = 15 - 2 * self.digital(n) if self.dac(n) else 0
            if self.reg(0xFF25) >> (n + 4) & 1: left += level
            if self.reg(0xFF25) >> n & 1: right += level
        nr50 = self.reg(0xFF24)
        self.sum_l += left * ((nr50 >> 4 & 7) + 1); self.sum_r += right * ((nr50 & 7) + 1); self.count += 1
        if d * RATE // GB != (d - 1) * RATE // GB:
            self.samples.append((self.sum_l * 64 // self.count, self.sum_r * 64 // self.count))
            self.sum_l = self.sum_r = self.count = 0
        for n in range(4):
            if self.on[n] and self.next[n] == d: self.channel_step(n)
        if self.m.sys(d) % 8192 == 0 and d != self.pulled: self.tick(d)

    def channel_step(self, n):
        if n < 2:
            self.pos[n] = (self.pos[n] + 1) % 8
            self.bit[n] = int(DUTY[self.reg(0xFF11 + 5 * n) >> 6][self.pos[n]])
        elif n == 2:
            self.last_read = self.next[2]; self.pos[2] = (self.pos[2] + 1) % 32
            byte = self.r[32 + self.pos[2] // 2]; self.buf = byte & 15 if self.pos[2] & 1 else byte >> 4
        elif self.reg(0xFF22) >> 4 < 14:
            x = self.lfsr; b = 1 - ((x ^ x >> 1) & 1)
            x = (x & 0x7FFF) | b << 15
            if self.reg(0xFF22) & 8: x = (x & ~0x80) | b << 7
            self.lfsr = x >> 1
        self.next[n] += self.period(n)

    # ------------------------------------------------------------ frame sequencer
    def tick(self, t):
        if self.skip: self.skip = False; return
        if not self.power: return
        s = self.step
        if s % 2 == 0:
            for n in range(4):
                if self.len_en[n] and self.length[n]:
                    self.length[n] -= 1
                    if self.length[n] == 0: self.on[n] = False
        if s in (2, 6): self.sweep_clock(t)
        if s == 7:
            for n in (0, 1, 3):
                if self.env_per[n]:
                    self.env_timer[n] -= 1
                    if self.env_timer[n] == 0:
                        self.env_timer[n] = self.env_per[n]
                        if self.env_up[n] and self.vol[n] < 15: self.vol[n] += 1
                        if not self.env_up[n] and self.vol[n] > 0: self.vol[n] -= 1
        self.step = (s + 1) % 8

    def sweep_calc(self):
        nr10 = self.reg(0xFF10); delta = self.shadow >> (nr10 & 7)
        if nr10 & 8: delta = -delta; self.neg_used = True
        new = self.shadow + delta
        if new > 2047: self.on[0] = False
        return new

    def sweep_clock(self, t):
        if not self.sweep_en: return
        self.sweep_timer -= 1
        if self.sweep_timer: return
        pace = self.reg(0xFF10) >> 4 & 7
        if not pace: self.sweep_timer = 8; return
        self.sweep_timer = pace
        was_on = self.on[0]; new = self.sweep_calc()
        if new <= 2047 and self.reg(0xFF10) & 7: self.shadow = new; self.freq[0] = new; self.sweep_calc()
        if was_on and not self.on[0]: self.sweep_off = t

    # ------------------------------------------------------------ writes
    def next_edge(self, t):
        """The T-state of the next fall of SYS bit 12 after t."""
        s = self.m.sys(t); return t + 8192 - s % 8192

    def no_len_next(self): return self.skip or self.step % 2 == 1

    def env_start(self, n):
        v = self.reg(0xFF12 + 5 * n); self.vol[n] = v >> 4; self.env_per[n] = v & 7; self.env_up[n] = bool(v & 8)
        self.env_timer[n] = (v & 7 or 8) + (1 if not self.skip and self.step == 7 else 0)

    def trigger(self, n, t):
        if n == 2 and self.on[2] and self.next[2] - t == 2:   # the DMG's corruption
            i = (self.pos[2] + 1) % 32 // 2
            if i < 4: self.r[32] = self.r[32 + i]
            else: self.r[32:36] = self.r[32 + (i & ~3):32 + (i & ~3) + 4]
        edge = self.next_edge(t)
        if edge <= t + 4: self.tick(edge); self.pulled = edge
        self.on[n] = True
        if self.length[n] == 0:
            cap = 256 if n == 2 else 64
            self.length[n] = cap - 1 if self.no_len_next() and self.len_en[n] else cap
        self.next[n] = t + self.period(n)
        if n == 0:
            self.env_start(0); self.next[0] += 8
            self.shadow = self.freq[0]; self.neg_used = False
            nr10 = self.reg(0xFF10); self.sweep_timer = (nr10 >> 4 & 7) or 8; self.sweep_en = bool(nr10 & 0x77)
            if nr10 & 7: self.sweep_calc()
        elif n == 1: self.env_start(1); self.next[1] += 8
        elif n == 2: self.pos[2] = 0; self.next[2] += 6
        else: self.env_start(3); self.lfsr = 0
        if not self.dac(n): self.on[n] = False

    def length_write(self, n, v): self.length[n] = 256 - v if n == 2 else 64 - (v & 63)

    def write(self, a, v, t):
        if 0xFF30 <= a < 0xFF40:
            if not self.on[2]: self.r[a - 0xFF10] = v
            elif self.last_read == t: self.r[32 + self.pos[2] // 2] = v
            return
        if a == 0xFF26:
            if v & 128 and not self.power:
                self.power = True; self.step = 0; self.pos[0] = self.pos[1] = 0; self.bit = [0, 0]; self.buf = 0
                self.skip = bool(self.m.sys(t + 4) & 4096)
            if not v & 128 and self.power:
                self.r[:22] = bytes(22); self.power = False
                for n in range(4): self.on[n] = False; self.len_en[n] = False
                self.freq = [0, 0, 0]
            return
        lengths = {0xFF11: 0, 0xFF16: 1, 0xFF1B: 2, 0xFF20: 3}
        if not self.power:
            if a in lengths: self.length_write(lengths[a], v)
            return
        old = self.reg(a); self.r[a - 0xFF10] = v
        if a == 0xFF10 and old & 8 and not v & 8 and self.neg_used: self.on[0] = False
        elif a in lengths: self.length_write(lengths[a], v)
        elif a in (0xFF12, 0xFF17, 0xFF21):
            n = (a - 0xFF12) // 5
            if self.on[n]:
                vol = self.vol[n]
                if old & 7 == 0: vol += 1
                elif not old & 8: vol += 2
                if (old ^ v) & 8: vol = 16 - vol
                self.vol[n] = vol & 15; self.env_per[n] = v & 7; self.env_up[n] = bool(v & 8)
            if not self.dac(n): self.on[n] = False
        elif a == 0xFF1A:
            if not self.dac(2): self.on[2] = False
        elif a in (0xFF13, 0xFF18, 0xFF1D):
            n = (a - 0xFF13) // 5; self.freq[n] = self.freq[n] & 0x700 | v
        elif a in (0xFF14, 0xFF19, 0xFF1E, 0xFF23):
            n = (a - 0xFF14) // 5
            if not self.len_en[n] and v & 64 and self.no_len_next() and self.length[n]:
                self.length[n] -= 1
                if self.length[n] == 0 and not v & 128: self.on[n] = False
            self.len_en[n] = bool(v & 64)
            if n < 3: self.freq[n] = self.freq[n] & 255 | (v & 7) << 8
            if v & 128: self.trigger(n, t)

    def div_write(self, t):
        """Before SYS becomes 0 at t."""
        if self.m.sys(t) & 4096: self.tick(t)

    def read(self, a, t):
        if 0xFF30 <= a < 0xFF40:
            if not self.on[2]: return self.r[a - 0xFF10]
            return self.r[32 + self.pos[2] // 2] if self.last_read == t else 0xFF
        if a == 0xFF26:
            v = (128 if self.power else 0) | 0x70 | sum(1 << n for n in range(4) if self.on[n])
            return v | 1 if self.sweep_off == t else v
        return self.r[a - 0xFF10] | MASK[a - 0xFF10]

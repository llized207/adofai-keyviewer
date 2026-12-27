#!/usr/bin/env python3
"""RNNoise v0.1.1 (BSD-3-Clause)의 rnn_data.c → data/rnnoise.bin (int8 가중치를 파일에 나온 순서대로 이어 붙인 것).
쓰는 법: python3 tools/make_rnnoise.py <rnnoise 폴더>/src/rnn_data.c"""
import re, struct, sys
src = open(sys.argv[1]).read()
out = b''; names = []
for name, n, body in re.findall(r'static const rnn_weight (\w+)\[(\d+)\] = \{(.*?)\};', src, re.S):
    v = [int(x) for x in re.findall(r'-?\d+', body)]
    assert len(v) == int(n), name
    out += struct.pack('%db' % len(v), *v); names.append((name, len(v)))
assert len(out) == 87503, (len(out), names)
open('data/rnnoise.bin', 'wb').write(out); print(names, len(out))

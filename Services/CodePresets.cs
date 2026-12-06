namespace GhostCodeOverlay.Services;

public sealed record CodePreset(string Name, string FileHint, string Content);

public static class CodePresets
{
    public static readonly IReadOnlyList<CodePreset> All = new List<CodePreset>
    {
        new(
            "Python — Async Stream",
            "stream_pipeline.py",
            """
            import asyncio
            from dataclasses import dataclass
            from typing import AsyncIterator, Optional

            @dataclass(slots=True)
            class TelemetryFrame:
                seq: int
                latency_ms: float
                payload: bytes
                verified: bool = True

            class RealtimeStreamPipeline:
                def __init__(self, max_buffer: int = 128) -> None:
                    self._queue: asyncio.Queue[TelemetryFrame] = asyncio.Queue(maxsize=max_buffer)
                    self._running: bool = False

                async def ingest(self, source: AsyncIterator[bytes]) -> None:
                    self._running = True
                    seq = 0
                    async for chunk in source:
                        if not self._running:
                            break
                        frame = TelemetryFrame(
                            seq=seq,
                            latency_ms=round((seq % 7) * 0.42 + 1.15, 2),
                            payload=chunk,
                        )
                        await self._queue.put(frame)
                        seq += 1

                async def dispatch(self) -> Optional[TelemetryFrame]:
                    if self._queue.empty():
                        return None
                    frame = await self._queue.get()
                    self._queue.task_done()
                    return frame
            """),
        new(
            "TypeScript — WebSocket Hub",
            "socket_hub.ts",
            """
            export interface SessionPacket<T = unknown> {
              readonly id: string;
              readonly timestamp: number;
              readonly channel: "sync" | "delta" | "heartbeat";
              readonly data: T;
            }

            export class ResilientSocketHub {
              private readonly listeners = new Map<string, Set<(p: SessionPacket) => void>>();
              private reconnectAttempt = 0;

              public subscribe(channel: string, handler: (p: SessionPacket) => void): () => void {
                const bucket = this.listeners.get(channel) ?? new Set();
                bucket.add(handler);
                this.listeners.set(channel, bucket);

                return () => bucket.delete(handler);
              }

              public emit<T>(channel: SessionPacket["channel"], data: T): SessionPacket<T> {
                const packet: SessionPacket<T> = {
                  id: crypto.randomUUID(),
                  timestamp: Date.now(),
                  channel,
                  data,
                };

                for (const fn of this.listeners.get(channel) ?? []) {
                  fn(packet);
                }
                return packet;
              }
            }
            """),
        new(
            "C# — Win32 Display Shield",
            "DisplayGuard.cs",
            """
            using System;
            using System.Runtime.InteropServices;

            namespace KernelDisplay;

            public sealed class DisplayShield
            {
                private const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

                [DllImport("user32.dll", SetLastError = true)]
                private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint affinity);

                public static bool ProtectWindow(IntPtr handle)
                {
                    if (handle == IntPtr.Zero)
                        return false;

                    // Excludes surface from WGC, DXGI Desktop Duplication & BitBlt
                    return SetWindowDisplayAffinity(handle, WDA_EXCLUDEFROMCAPTURE);
                }
            }
            """),
        new(
            "C++ — Ring Buffer",
            "ring_buffer.hpp",
            """
            #pragma once
            #include <atomic>
            #include <array>
            #include <optional>

            template <typename T, size_t Capacity>
            class LockFreeRingBuffer {
            public:
                bool push(const T& item) noexcept {
                    const size_t head = head_.load(std::memory_order_relaxed);
                    const size_t next = (head + 1) % Capacity;
                    if (next == tail_.load(std::memory_order_acquire)) {
                        return false; // buffer full
                    }
                    storage_[head] = item;
                    head_.store(next, std::memory_order_release);
                    return true;
                }

                std::optional<T> pop() noexcept {
                    const size_t tail = tail_.load(std::memory_order_relaxed);
                    if (tail == head_.load(std::memory_order_acquire)) {
                        return std::nullopt;
                    }
                    T value = storage_[tail];
                    tail_.store((tail + 1) % Capacity, std::memory_order_release);
                    return value;
                }

            private:
                std::array<T, Capacity> storage_{};
                std::atomic<size_t> head_{0};
                std::atomic<size_t> tail_{0};
            };
            """),
        new(
            "Rust — Tokio Async Actor",
            "actor.rs",
            """
            #[derive(Debug, Clone)]
            pub struct EventEnvelope {
                pub id: u64,
                pub topic: String,
                pub payload: Vec<u8>,
            }

            pub async fn run_actor(mut rx: tokio::sync::mpsc::Receiver<EventEnvelope>) {
                let mut processed: u64 = 0;
                while let Some(msg) = rx.recv().await {
                    processed += 1;
                    println!("handled #{} on topic '{}'", processed, msg.topic);
                }
            }
            """),
        new(
            "Go — Concurrent Worker Pool",
            "worker_pool.go",
            """
            package pool

            import "sync"

            func Dispatch[T any](jobs <-chan T, workers int, fn func(T)) {
                var wg sync.WaitGroup
                for i := 0; i < workers; i++ {
                    wg.Add(1)
                    go func() {
                        defer wg.Done()
                        for item := range jobs {
                            fn(item)
                        }
                    }()
                }
                wg.Wait()
            }
            """)
    };
}

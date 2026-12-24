package dev.linkmic.app;

import android.Manifest;
import android.content.Intent;
import android.media.AudioRecord;
import android.media.audiofx.AudioEffect;
import android.media.audiofx.NoiseSuppressor;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.List;
import java.util.concurrent.BlockingQueue;
import java.util.concurrent.atomic.AtomicInteger;
import org.junit.After;
import org.junit.Before;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.Robolectric;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.annotation.Config;
import org.robolectric.annotation.Implementation;
import org.robolectric.annotation.Implements;
import org.robolectric.annotation.RealObject;
import org.robolectric.android.controller.ServiceController;
import org.robolectric.shadows.ShadowAudioEffect;
import org.robolectric.shadows.ShadowAudioRecord;
import org.robolectric.util.ReflectionHelpers;
import static org.junit.Assert.*;
import static org.robolectric.Shadows.shadowOf;

@RunWith(RobolectricTestRunner.class)
@Config(sdk = 35)
public class MicCaptureTest {
    private static final long SESSION = 42;
    private ServiceController<MicService> controller;
    private MicService service;

    @Before public void setup() {
        controller = Robolectric.buildService(MicService.class).create();
        service = controller.get();
        shadowOf(service).grantPermissions(Manifest.permission.RECORD_AUDIO);
        MicService.active = true;
        MicService.status = UiStatus.message(R.string.connected_wifi);
    }

    @After public void cleanup() {
        ShadowAudioRecord.clearSource();
        controller.destroy();
    }

    @Test public void deadRecorderIsRecreatedOnceAndPreservesSessionAndSequence() {
        List<AudioRecord> recorders = new ArrayList<>();
        ShadowAudioRecord.setSourceProvider(new ShadowAudioRecord.AudioRecordSourceProvider() {
            private ShadowAudioRecord.AudioRecordSource source;
            @Override public ShadowAudioRecord.AudioRecordSource get(AudioRecord recorder) {
                if (recorders.isEmpty() || recorders.get(recorders.size() - 1) != recorder) {
                    if (!recorders.isEmpty()) assertEquals(AudioRecord.STATE_UNINITIALIZED, recorders.get(0).getState());
                    recorders.add(recorder);
                    source = frameThenError(AudioRecord.ERROR_DEAD_OBJECT);
                }
                return source;
            }
        });

        service.capture(SESSION);

        assertEquals(2, recorders.size());
        assertEquals(AudioRecord.STATE_UNINITIALIZED, recorders.get(1).getState());
        BlockingQueue<byte[]> frames = ReflectionHelpers.getField(service, "queue");
        assertEquals(2, frames.size());
        assertFrame(frames.remove(), 0);
        assertFrame(frames.remove(), 1);
        assertEquals(R.string.error_microphone_read, MicService.status.message);
    }

    @Test @Config(shadows = FailingNoiseSuppressor.class)
    public void aFailedNoiseSuppressorStillAllowsEchoCancellationAndCapture() {
        ShadowAudioEffect.addEffect(new AudioEffect.Descriptor(AudioEffect.EFFECT_TYPE_NS.toString(),
                AudioEffect.EFFECT_TYPE_NS.toString(), "Pre Processing", "Noise suppression", "LinkMic test"));
        ShadowAudioEffect.addEffect(new AudioEffect.Descriptor(AudioEffect.EFFECT_TYPE_AEC.toString(),
                AudioEffect.EFFECT_TYPE_AEC.toString(), "Pre Processing", "Echo cancellation", "LinkMic test"));
        ShadowAudioRecord.setSource(frameThenError(AudioRecord.ERROR_BAD_VALUE));

        service.capture(SESSION);

        assertTrue(FailingNoiseSuppressor.echoEnabled);
        assertTrue(ShadowAudioEffect.getAudioEffects().isEmpty());
        BlockingQueue<byte[]> frames = ReflectionHelpers.getField(service, "queue");
        assertEquals(1, frames.size());
        assertFrame(frames.remove(), 0);
    }

    @Test public void disconnectSkipsRecorderRecreation() {
        AtomicInteger reads = new AtomicInteger();
        ShadowAudioRecord.setSource(new ShadowAudioRecord.AudioRecordSource() {
            @Override public int readInShortArray(short[] target, int offset, int length, boolean blocking) {
                reads.incrementAndGet();
                service.onStartCommand(new Intent(service, MicService.class).setAction(MicService.ACTION_STOP), 0, 1);
                return AudioRecord.ERROR_DEAD_OBJECT;
            }
        });

        service.capture(SESSION);

        assertEquals(1, reads.get());
        assertEquals(R.string.connection_disconnected, MicService.status.message);
    }

    private static ShadowAudioRecord.AudioRecordSource frameThenError(int error) {
        return new ShadowAudioRecord.AudioRecordSource() {
            private boolean sentFrame;
            @Override public int readInShortArray(short[] target, int offset, int length, boolean blocking) {
                if (sentFrame) return error;
                sentFrame = true;
                Arrays.fill(target, offset, offset + length, (short) 1200);
                return length;
            }
        };
    }

    private static void assertFrame(byte[] packet, int sequence) {
        ByteBuffer frame = ByteBuffer.wrap(packet).order(ByteOrder.LITTLE_ENDIAN);
        assertEquals(sequence, frame.getInt(8));
        assertEquals(SESSION, Integer.toUnsignedLong(frame.getInt(28)));
        assertEquals(1200, frame.getShort(32));
    }

    @Implements(AudioEffect.class)
    public static class FailingNoiseSuppressor extends ShadowAudioEffect {
        @RealObject private AudioEffect effect;
        static boolean echoEnabled;

        @Implementation @Override protected int native_setEnabled(boolean enabled) {
            if (effect instanceof NoiseSuppressor) throw new IllegalStateException("Simulated noise suppressor failure");
            echoEnabled = enabled;
            return super.native_setEnabled(enabled);
        }
    }
}

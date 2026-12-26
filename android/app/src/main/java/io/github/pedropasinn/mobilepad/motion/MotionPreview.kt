package io.github.pedropasinn.mobilepad.motion

import java.nio.ByteBuffer
import java.nio.ByteOrder

/** Type 39, only for a Companion advertising preview v1. Never used as game input. */
internal object MotionPreview {
    const val TILT = 1
    const val SHAKE = 2
    const val IMU = 4
    const val DSU = 8
    const val HIT = 16
    const val PITCH = 32

    fun encode(enabled: Int, fresh: Int, x: Short, y: Short, shakeG: Float, sample: MotionSample?): ByteArray {
        val bytes = ByteBuffer.allocate(24).order(ByteOrder.LITTLE_ENDIAN)
        bytes.put(enabled.toByte()).put(fresh.toByte()).putShort(x).putShort(y)
            .putShort((shakeG * 1000f).toInt().coerceIn(0, 32767).toShort())
        if (sample != null) bytes.put(sample.encode())
        return bytes.array()
    }
}

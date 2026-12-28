using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(BlockPuzzleView))]
public sealed class BlockPuzzleGame : MonoBehaviour
{
    [Header("Board")]
    [SerializeField, Min(4)] private int width = 10;
    [SerializeField, Min(4)] private int height = 20;

    [Header("Timing")]
    [SerializeField, Min(0.01f)] private float fallInterval = 0.65f;
    [SerializeField, Min(0.01f)] private float softDropInterval = 0.055f;
    [SerializeField, Min(0.01f)] private float moveRepeatDelay = 0.16f;
    [SerializeField, Min(0.01f)] private float moveRepeatInterval = 0.055f;

    private const int Empty = 0;
    private const int LinePiece = 1;
    private const int SquarePiece = 2;

    // 각 블록을 이루는 네 칸을 기준점에서의 거리로 적는다. 순서는 I, O, T, S, Z, J, L이다.
    private static readonly Vector2Int[][] Shapes =
    {
        new[] { new Vector2Int(-1, 0), Vector2Int.zero, Vector2Int.right, new Vector2Int(2, 0) },
        new[] { Vector2Int.zero, Vector2Int.right, Vector2Int.up, new Vector2Int(1, 1) },
        new[] { new Vector2Int(-1, 0), Vector2Int.zero, Vector2Int.right, Vector2Int.up },
        new[] { new Vector2Int(-1, 0), Vector2Int.zero, Vector2Int.up, new Vector2Int(1, 1) },
        new[] { new Vector2Int(-1, 1), Vector2Int.up, Vector2Int.zero, Vector2Int.right },
        new[] { new Vector2Int(-1, 1), new Vector2Int(-1, 0), Vector2Int.zero, Vector2Int.right },
        new[] { new Vector2Int(1, 1), new Vector2Int(-1, 0), Vector2Int.zero, Vector2Int.right }
    };

    private readonly int[] pieceBag = { 1, 2, 3, 4, 5, 6, 7 };
    private int bagIndex;
    private int[,] lockedCells;
    private BlockPuzzleView view;
    private Vector2Int[] fallingCells = new Vector2Int[4];
    private Vector2Int[] rotatedCells = new Vector2Int[4];
    private Vector2Int origin;
    private int piece;
    private bool gameOver;
    private float fallProgress;
    private int moveDirection;
    private float moveTimeRemaining;

    private void Start()
    {
        lockedCells = new int[width, height];
        view = GetComponent<BlockPuzzleView>();
        view.Initialize(width, height);
        bagIndex = pieceBag.Length;
        SpawnPiece();
        RefreshView();
    }

    private void Update()
    {
        if (gameOver)
            return;

        Keyboard keyboard = Keyboard.current;
        float deltaTime = Time.deltaTime;
        bool changed = MoveHorizontally(keyboard, deltaTime);

        if (keyboard != null && keyboard.upArrowKey.wasPressedThisFrame)
            changed |= TryRotate();

        if (keyboard != null && keyboard.spaceKey.wasPressedThisFrame)
        {
            HardDrop();
            RefreshView();
            return;
        }

        bool softDrop = keyboard != null && keyboard.downArrowKey.isPressed;
        if (keyboard != null && keyboard.downArrowKey.wasPressedThisFrame)
            fallProgress = 1f;
        else
            fallProgress += deltaTime / (softDrop ? softDropInterval : fallInterval);

        while (fallProgress >= 1f)
        {
            fallProgress -= 1f;
            changed = true;
            if (!TryMove(Vector2Int.down))
            {
                LockPiece();
                break;
            }
        }

        if (changed)
            RefreshView();
    }

    private bool MoveHorizontally(Keyboard keyboard, float deltaTime)
    {
        bool leftPressed = keyboard?.leftArrowKey.wasPressedThisFrame == true;
        bool rightPressed = keyboard?.rightArrowKey.wasPressedThisFrame == true;
        bool leftHeld = leftPressed || keyboard?.leftArrowKey.isPressed == true;
        bool rightHeld = rightPressed || keyboard?.rightArrowKey.isPressed == true;
        int direction = (rightHeld ? 1 : 0) - (leftHeld ? 1 : 0);

        if (direction == 0)
        {
            moveDirection = 0;
            return false;
        }

        Vector2Int step = new Vector2Int(direction, 0);
        if (direction != moveDirection || leftPressed || rightPressed)
        {
            moveDirection = direction;
            moveTimeRemaining = moveRepeatDelay;
            return TryMove(step);
        }

        bool moved = false;
        moveTimeRemaining -= deltaTime;
        while (moveTimeRemaining <= 0f)
        {
            moveTimeRemaining += moveRepeatInterval;
            moved |= TryMove(step);
        }

        return moved;
    }

    private bool TryMove(Vector2Int step)
    {
        Vector2Int nextOrigin = origin + step;
        if (!CanPlace(fallingCells, nextOrigin))
            return false;

        origin = nextOrigin;
        return true;
    }

    private bool TryRotate()
    {
        if (piece == SquarePiece)
            return false;

        // 긴 막대는 칸과 칸 사이를 중심으로, 나머지는 기준 칸을 중심으로 시계 방향으로 돌린다.
        int offsetX = piece == LinePiece ? 1 : 0;
        for (int i = 0; i < fallingCells.Length; i++)
        {
            Vector2Int cell = fallingCells[i];
            rotatedCells[i] = new Vector2Int(cell.y + offsetX, -cell.x);
        }

        if (!CanPlace(rotatedCells, origin))
            return false;

        (fallingCells, rotatedCells) = (rotatedCells, fallingCells);
        return true;
    }

    private bool CanPlace(Vector2Int[] cells, Vector2Int position)
    {
        foreach (Vector2Int offset in cells)
        {
            Vector2Int cell = position + offset;
            if (cell.x < 0 || cell.x >= width || cell.y < 0 || cell.y >= height)
                return false;

            if (lockedCells[cell.x, cell.y] != Empty)
                return false;
        }

        return true;
    }

    private void HardDrop()
    {
        // 한 칸씩 검사해 바로 아래의 블록을 통과하지 않게 한다.
        while (TryMove(Vector2Int.down))
        {
        }

        LockPiece();
    }

    private void LockPiece()
    {
        foreach (Vector2Int offset in fallingCells)
        {
            Vector2Int cell = origin + offset;
            lockedCells[cell.x, cell.y] = piece;
        }

        ClearFullRows();
        SpawnPiece();
    }

    private void ClearFullRows()
    {
        // 아래에서부터 남길 줄을 모으면 연속으로 가득 찬 줄도 한 번에 없앨 수 있다.
        int writeRow = 0;
        for (int readRow = 0; readRow < height; readRow++)
        {
            if (IsFullRow(readRow))
                continue;

            if (writeRow != readRow)
            {
                for (int x = 0; x < width; x++)
                    lockedCells[x, writeRow] = lockedCells[x, readRow];
            }

            writeRow++;
        }

        for (int y = writeRow; y < height; y++)
        {
            for (int x = 0; x < width; x++)
                lockedCells[x, y] = Empty;
        }
    }

    private bool IsFullRow(int y)
    {
        for (int x = 0; x < width; x++)
        {
            if (lockedCells[x, y] == Empty)
                return false;
        }

        return true;
    }

    private void SpawnPiece()
    {
        // 일곱 종류를 한 번씩 뽑은 다음 다시 섞는다.
        if (bagIndex == pieceBag.Length)
        {
            for (int i = pieceBag.Length - 1; i > 0; i--)
            {
                int other = Random.Range(0, i + 1);
                (pieceBag[i], pieceBag[other]) = (pieceBag[other], pieceBag[i]);
            }

            bagIndex = 0;
        }

        piece = pieceBag[bagIndex++];
        Shapes[piece - 1].CopyTo(fallingCells, 0);
        origin = new Vector2Int((width - 1) / 2, height - 2);
        fallProgress = 0f;
        gameOver = !CanPlace(fallingCells, origin);
    }

    private void RefreshView()
    {
        view.Draw(lockedCells, fallingCells, origin, piece, gameOver);
    }
}

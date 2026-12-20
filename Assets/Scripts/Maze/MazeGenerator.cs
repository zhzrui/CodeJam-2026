using UnityEngine;
using System.Collections.Generic;

public class MazeGenerator : MonoBehaviour
{
    [Header("Grid")]
    public Grid grid;
    public Collider floorCollider;

    [Header("Walls")]
    public GameObject wallPrefab;
    public float wallYOffset = 0f;
    private int width;
    private int height;

    private int[,] maze;
    private Vector3Int startCell;
    //private List<GameObject> generatedWalls = new List<GameObject>();

    // CORRIDORS
    private Vector2Int[] directions =
    {
        Vector2Int.up,
        Vector2Int.down,
        Vector2Int.left,
        Vector2Int.right
    };

    [Header("Rooms")]
    public int roomCount = 7;
    public int minRoomSize = 2;
    public int maxRoomSize = 4;
    public int roomSpacing = 10;

    private List<RectInt> rooms = new List<RectInt>();


    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        if (grid == null || floorCollider == null || wallPrefab == null)
        {
            Debug.LogError("mazegenerator.cs missing references");
            return;
        }

        //Debug.Log("maze generation started");
        CalculateBounds();
        InitializeGrid();
        
        GenerateMaze(1, 1);
        GenerateRooms();

        RemoveDeadEnds();
        ValidateMaze();

        BuildMaze();
    }

    // Update is called once per frame
    //void Update()
    //{
        
    //}

    // use floor gameobject bounds
    void CalculateBounds()
    {
        Bounds bounds = floorCollider.bounds;
        width = Mathf.FloorToInt(bounds.size.x/grid.cellSize.x);
        height = Mathf.FloorToInt(bounds.size.z/grid.cellSize.y);

        if (width % 2 == 0)
        {
            width--;
        }
        if (height % 2 == 0)
        {
            height--;
        }
        
        // calculate actual maze size
        float mazeWidth = width * grid.cellSize.x;
        float mazeHeight = height * grid.cellSize.y;

        Vector3 bottomLeft = new Vector3(bounds.center.x - mazeWidth / 2f, bounds.max.y, bounds. center.z - mazeHeight/2f);
        startCell = grid.WorldToCell(bottomLeft);
        startCell.z = 0;
    }

    void InitializeGrid()
    {
        maze = new int[width, height];
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                //bool isBorder = x == 0 || y == 0 || x == width - 1 || y == height - 1;
                //maze[x, y] = isBorder ? 1 : 0;
                maze[x, y] = 1;
            }
        }
    }

    void SpawnWall(int x, int y)
    {
        Vector3Int cell = startCell + new Vector3Int(x, y, 0);

        Vector3 position = grid.GetCellCenterWorld(cell);
        position.y = floorCollider.bounds.max.y + wallYOffset;
        
        Instantiate(wallPrefab, position, wallPrefab.transform.rotation, grid.transform);
    }

    void BuildMaze()
    {
        int wallCount = 0;
        
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                if (maze[x, y] == 1)
                {
                    SpawnWall(x, y);
                    wallCount++;
                }
            }
        }
        //Debug.Log("generated " + wallCount + " walls");
    }

    // GENERATING THE MAZE CORRIDORS
    void GenerateMaze(int x, int y)
    {
        maze[x, y] = 0;
        List<Vector2Int> shuffledDirections = new List<Vector2Int>(directions);

        // randomize directions
        for (int i = shuffledDirections.Count - 1; i > 0; i--)
        {
            int index = Random.Range(0, i + 1);
            Vector2Int temp = shuffledDirections[i];
            shuffledDirections[i] = shuffledDirections[index];
            shuffledDirections[index] = temp;
        }

        foreach (Vector2Int dir in shuffledDirections)
        {
            int nextX = x + dir.x * 2;
            int nextY = y + dir.y * 2;

            if (IsInside(nextX, nextY) && maze[nextX, nextY] == 1)
            {
                maze[x + dir.x, y + dir.y] = 0; // remove wall between two cells
                GenerateMaze(nextX, nextY); // cont generating corridors
            }
        }
    }
    bool IsInside(int x, int y)
    {
        return x > 0 && x < width - 1 && y > 0 && y < height - 1;
    }

    // GENERATING MAZE ROOMS
    // remove the dead ends at the same time
    void GenerateRooms()
    {
        rooms.Clear();
        int attempts = 0;
        int maxAttempts = 200;

        while (rooms.Count < roomCount && attempts < maxAttempts)
        {
            attempts++;

            int roomWidth = Random.Range(minRoomSize, maxRoomSize + 1);
            int roomHeight = Random.Range(minRoomSize, maxRoomSize + 1);

            // get rid of rooms that are too close to borders
            if (roomWidth > width - 2  || roomHeight > height - 2)
            {
                continue;
            }
            
            int x = Random.Range(1, width - roomWidth);
            int y = Random.Range(1, height - roomHeight);

            RectInt newRoom = new RectInt(x, y, roomWidth, roomHeight);
            if (RoomOverlaps(newRoom))
            {
                continue;
            }
            
            rooms.Add(newRoom);

            // removing walls inside of the room
            for (int rx = newRoom.xMin; rx < newRoom.xMax; rx++)
            {
                for (int ry = newRoom.yMin; ry < newRoom.yMax; ry++)
                {
                    maze[rx, ry] = 0;
                }
            }
        }

    }

    // avoids spawning rooms on top of each other
    bool RoomOverlaps(RectInt newRoom)
    {
        RectInt expandedRoom = new RectInt(
            newRoom.x - roomSpacing,
            newRoom.y - roomSpacing,
            newRoom.width + roomSpacing * 2,
            newRoom.height + roomSpacing * 2
        );

        foreach (RectInt room in rooms)
        {
            if (expandedRoom.Overlaps(room))
            {
                return true;
            }
        }
        return false;
    }

    // removing the dead ends
    // dead end = only has one walkable neighbour -> count
    int CountWalkableNeighbours(int x, int y)
    {
        int count = 0;
        foreach (Vector2Int dir in directions)
        {
            int nx = x + dir.x;
            int ny = y + dir.y;

            if (IsInside(nx, ny) && maze[nx,ny] == 0)
            {
                count++;
            }
        }

        return count;
    }

    void RemoveDeadEnds()
    {
        // ignore walls
        // ignore non dead end cells
        // remove walls that connect passages
        int removedDeadEnds = 0;

        for (int x = 1; x < width - 1; x++)
        {
            for (int y = 1; y < height - 1; y++)
            {

                // maze walls
                if (maze[x, y] != 0)
                {
                    continue;
                }

                // not deadends
                if (CountWalkableNeighbours(x, y) != 1)
                {
                    continue;
                }


                List<Vector2Int> candidates = new List<Vector2Int>();
                foreach (Vector2Int dir in directions)
                {
                    int nx = x + dir.x;
                    int ny = y + dir.y;

                    if (maze[nx,ny] != 1)
                    {
                        continue;
                    }

                    if (!IsInside(nx,ny))
                    {
                        continue;
                    }

                    if (CountWalkableNeighbours(nx,ny) >= 2)
                    {
                        candidates.Add(new Vector2Int(nx,ny));
                    }
                }

                if (candidates.Count > 0)
                {
                    Vector2Int selected = candidates[Random.Range(0, candidates.Count)];
                    maze[selected.x,selected.y] = 0;
                    removedDeadEnds++;
                }
            }
        }
    }

    // check for remaining dead ends
    void ValidateMaze()
    {
        int deadEnds = 0;
        for (int x = 1; x < width - 1; x++)
        {
            for (int y = 1; y < height - 1; y++)
            {
                if (maze[x, y] == 0 && CountWalkableNeighbours(x, y) <= 1)
                {
                    deadEnds++;
                }
            }
        }

        Debug.Log("remaining dead ends: " + deadEnds);
    }

}
